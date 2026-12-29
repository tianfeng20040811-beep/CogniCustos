using System.Collections.Concurrent;
using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 46, 2-3: materials whose file changed after import.</summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>2-3 R3: the material an import of this file replaces (the same path; a review sheet never), or null.</summary>
    private static KnowledgeDocument? OldVersionOf(SqliteKnowledgeBase store, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var full = Path.GetFullPath(path);
        return store.Documents().FirstOrDefault(d => d.Kind != "review" && string.Equals(d.Path, full, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 2-3 R4, R5, after the swap: review points follow the new pages, and page names and flags go to the new version's
    /// SHA-256 for pages whose text did not change. The import itself is done; a failure here is written to the log and
    /// leaves the new version in place.
    /// </summary>
    private (int Marks, int Review) FollowNewVersion(SqliteKnowledgeBase store, KnowledgeDocument old,
        IReadOnlyDictionary<int, string> oldPages, KnowledgeDocument stored, IReadOnlyList<string> pages)
    {
        var review = 0;
        var marks = 0;
        if (stored.Path is { } path)
        {
            try
            {
                var (moved, missing) = _rt.Study.ReviewFollowNewVersion(path, pages);
                review = moved + missing;
            }
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or ArgumentException)
            {
                Console.Error.WriteLine($"[kb] review points not followed: {ex.Message}");
            }
        }

        // an older row saved after its import never learnt its SHA-256 (R1), so its marks cannot be found
        if (old.Sha256 is { } before && stored.Sha256 is { } after)
        {
            try
            {
                marks = KnowledgeVersions.CarryMarks(ReaderMarksStore, before, oldPages, old.Pages, after, store.PageTexts(stored.Id), stored.Pages);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
            {
                Console.Error.WriteLine($"[kb] page names and flags not carried: {ex.Message}");
            }
        }

        return (marks, review);
    }

    /// <summary>R2: what the last look found for a material, with the file's time and size then; a new time or size looks again.</summary>
    private readonly ConcurrentDictionary<long, (DateTime Time, long Size, string? Sha256, bool Changed)> _fileLooks = new();

    private bool FileChangedOf(KnowledgeDocument d) => _fileLooks.TryGetValue(d.Id, out var look) && look.Changed && look.Sha256 == d.Sha256;

    public Task<IReadOnlyList<string>> KnowledgeChangedFilesAsync(CancellationToken ct = default)
    {
        if (KnowledgeStore is not { } store) return Task.FromResult<IReadOnlyList<string>>([]);
        return Task.Run<IReadOnlyList<string>>(() =>
        {
            var changed = new List<string>();
            foreach (var d in store.Documents())
            {
                ct.ThrowIfCancellationRequested();
                if (OriginOf(d) is not (KnowledgeOrigin.Local or KnowledgeOrigin.Portal) || FileOf(d) is not { } file) continue;
                DateTime time;
                long size;
                try
                {
                    var info = new FileInfo(file);
                    (time, size) = (info.LastWriteTimeUtc, info.Length);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                var isChanged = _fileLooks.TryGetValue(d.Id, out var look) && look.Time == time && look.Size == size && look.Sha256 == d.Sha256
                    ? look.Changed
                    : KnowledgeFiles.Changed(d, file, store);
                _fileLooks[d.Id] = (time, size, d.Sha256, isChanged);
                if (isChanged) changed.Add(d.Id.ToString(CultureInfo.InvariantCulture));
            }

            return changed;
        }, ct);
    }
}
