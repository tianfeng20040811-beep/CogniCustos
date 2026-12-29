namespace CogniCustos.Selftest;

/// <summary>
/// A check that cannot run in this environment at all (for example a sandbox that forbids storing the
/// test certificate's private key). The runner prints SKIP and counts it apart from PASS and FAIL.
/// </summary>
internal sealed class CheckSkippedException(string why) : Exception(why);
