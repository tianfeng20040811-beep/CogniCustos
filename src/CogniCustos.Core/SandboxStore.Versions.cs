using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Design 47, 3-5: one kept version of a section of the AI notes, or of the guidance, as it was saved.</summary>
/// <param name="ByStudent">The student saved it (a rewrite, or an earlier version used again); otherwise the AI wrote it.</param>
public sealed record SandboxVersion(int Id, string Text, DateTimeOffset At, bool ByStudent)
{
    /// <summary>The version in use now: the newest.</summary>
    public bool Current { get; init; }

    /// <summary>The student's last own save: the assistant still takes the student's lines from it (R4).</summary>
    public bool LastOwn { get; init; }
}

/// <summary>Design 47, 3-5 R4: what deleting a version did.</summary>
public enum SandboxVersionDelete
{
    Deleted,
    Missing,
    Current,
    LastOwn,
}

/// <summary>
/// Design 47, 3-5: the versions every save leaves behind (<see cref="Record"/> never overwrites), listed, used again and
/// deleted. Nothing here changes the database version: the rows were always kept, only the history page reads them.
/// </summary>
public sealed partial class SandboxStore
{
    /// <summary>R5: how many versions a section keeps.</summary>
    public const int VersionsKept = 20;

    /// <summary>R1: the sections with a history. The proposals are a running list and have none.</summary>
    public static readonly IReadOnlyList<string> VersionSections = ["brief", "notes", "output", GuidanceSection];

    /// <summary>R6: where the digests of deleted AI versions are kept (source_ref = the section). Never any text.</summary>
    private const string AiLinesSection = "ai-lines";

    /// <summary>The kept versions of one section, newest first.</summary>
    public IReadOnlyList<SandboxVersion> Versions(string section)
    {
        section = VersionSection(section);
        if (_connectionString is null) return [];
        using var conn = Open();
        return ReadVersions(conn, null, section);
    }

    /// <summary>How many versions each section with a history has; a section never written is left out.</summary>
    public IReadOnlyDictionary<string, int> VersionCounts()
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (_connectionString is null) return counts;
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT section, COUNT(*) FROM sandbox_entries
            WHERE section IN ({string.Join(", ", VersionSections.Select((_, i) => "$s" + i))}) AND kind IN ('section', 'user-edit')
            GROUP BY section;
            """;
        for (var i = 0; i < VersionSections.Count; i++) cmd.Parameters.AddWithValue("$s" + i, VersionSections[i]);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) counts[reader.GetString(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>
    /// R3: an earlier version used again: it is saved once more, as the student's change, and the old rows stay. The guidance
    /// goes through <see cref="SetGuidanceAsync"/>. False when the version is gone, is the one in use, or reads the same as it.
    /// </summary>
    public async Task<bool> RestoreAsync(string section, int versionId, CancellationToken ct = default)
    {
        section = VersionSection(section);
        var versions = Versions(section);
        var version = versions.FirstOrDefault(v => v.Id == versionId);
        if (version is null || version.Current || version.Text == versions[0].Text) return false;
        if (section == GuidanceSection) await SetGuidanceAsync(version.Text, ct).ConfigureAwait(false);
        else await EditSectionAsync(section, version.Text, ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>R4: one version deleted, unless it is the one in use or the student's last own save (R6, R7 on the way).</summary>
    public SandboxVersionDelete DeleteVersion(string section, int versionId)
    {
        section = VersionSection(section);
        if (_connectionString is null) return SandboxVersionDelete.Missing;

        _gate.Wait();
        try
        {
            using var conn = Open();
            Exec(conn, "PRAGMA secure_delete = ON;");
            using var tx = conn.BeginTransaction();
            var version = ReadVersions(conn, tx, section).FirstOrDefault(v => v.Id == versionId);
            if (version is null) return SandboxVersionDelete.Missing;
            if (version.Current) return SandboxVersionDelete.Current;
            if (version.LastOwn) return SandboxVersionDelete.LastOwn;
            Remove(conn, tx, section, [version]);
            tx.Commit();
            return SandboxVersionDelete.Deleted;
        }
        finally { _gate.Release(); }
    }

    /// <summary>R5: every section with a history down to <see cref="VersionsKept"/> versions (once at start-up). Returns how many went.</summary>
    public int PruneVersions()
    {
        if (_connectionString is null) return 0;

        _gate.Wait();
        try
        {
            using var conn = Open();
            Exec(conn, "PRAGMA secure_delete = ON;");
            using var tx = conn.BeginTransaction();
            var removed = VersionSections.Sum(section => Prune(conn, tx, section));
            tx.Commit();
            return removed;
        }
        finally { _gate.Release(); }
    }

    /// <summary>R5 after a save, inside the gate. A failure leaves one version too many until the next save or start.</summary>
    private void PruneAfterWrite(string section)
    {
        if (_connectionString is null) return;
        try
        {
            using var conn = Open();
            Exec(conn, "PRAGMA secure_delete = ON;");
            using var tx = conn.BeginTransaction();
            if (Prune(conn, tx, section) > 0) tx.Commit();
        }
        catch (SqliteException) { /* the save itself is in; the extra version goes next time */ }
    }

    /// <summary>R5: the oldest go first; the one in use and the student's last own save stay and count among the kept.</summary>
    private static int Prune(SqliteConnection conn, SqliteTransaction tx, string section)
    {
        var versions = ReadVersions(conn, tx, section);
        if (versions.Count <= VersionsKept) return 0;

        var kept = versions.Count(v => v.Current || v.LastOwn);
        var drop = new List<SandboxVersion>();
        foreach (var version in versions)
        {
            if (version.Current || version.LastOwn) continue;
            if (kept < VersionsKept) kept++;
            else drop.Add(version);
        }

        Remove(conn, tx, section, drop);
        return drop.Count;
    }

    /// <summary>
    /// Deletes versions. R6 first: an AI version leaves the digest of each of its lines with its row's number, and no text, so
    /// <see cref="StudentLines"/> still tells the AI's lines from the student's once the row is gone.
    /// </summary>
    private static void Remove(SqliteConnection conn, SqliteTransaction tx, string section, IReadOnlyList<SandboxVersion> drop)
    {
        if (drop.Count == 0) return;
        // a line of the student's that the AI's text repeats or keeps stays the student's
        var ai = Authors(conn, tx, section).Ai;
        var digests = drop.Where(v => !v.ByStudent)
            .SelectMany(v => Lines(v.Text).Select(Digest).Where(ai.Contains).Select(digest => $"{v.Id} {digest}"))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (digests.Count > 0) Insert(conn, tx, AiLinesSection, "ai-lines", string.Join("\n", digests), section, "open");

        foreach (var version in drop)
        {
            using var del = conn.CreateCommand();
            del.Transaction = tx;
            del.CommandText = "DELETE FROM sandbox_entries WHERE id = $id AND section = $s;";
            del.Parameters.AddWithValue("$id", version.Id);
            del.Parameters.AddWithValue("$s", section);
            del.ExecuteNonQuery();
        }
    }

    private static List<SandboxVersion> ReadVersions(SqliteConnection conn, SqliteTransaction? tx, string section)
    {
        var rows = new List<(int Id, string Kind, string Text, DateTimeOffset At)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                SELECT id, kind, text, created_at FROM sandbox_entries
                WHERE section = $s AND kind IN ('section', 'user-edit') ORDER BY id DESC;
                """;
            cmd.Parameters.AddWithValue("$s", section);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                rows.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2),
                    DateTimeOffset.TryParse(reader.GetString(3), out var at) ? at : DateTimeOffset.MinValue));
        }

        var lastOwn = rows.FirstOrDefault(r => r.Kind == "user-edit").Id;
        return rows.Select((r, i) => new SandboxVersion(r.Id, r.Text, r.At, r.Kind == "user-edit")
        {
            Current = i == 0,
            LastOwn = r.Kind == "user-edit" && r.Id == lastOwn,
        }).ToList();
    }

    /// <summary>R6: SHA-256 of one line, the first 16 hex digits.</summary>
    public static string Digest(string line) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(line)))[..16].ToLowerInvariant();

    private static string VersionSection(string section)
    {
        section = (section ?? string.Empty).Trim().ToLowerInvariant();
        if (!VersionSections.Contains(section))
            throw new ArgumentException($"section must be one of: {string.Join(", ", VersionSections)}");
        return section;
    }
}
