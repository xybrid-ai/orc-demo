using System;

// One-shot delivery cues, independent of the duration of a voice clip or subtitle phrase.
internal static class NightWatchPerformance
{
    internal const string Shelter = "shelter";
    internal const string Incredulous = "incredulous";
    internal const string Approval = "approval";
    internal const string Smirk = "smirk";

    internal static float SmirkWeight(float elapsed)
    {
        // Catch the opening "Hah", then let the corner fall more slowly than it rose.
        if (elapsed <= .1f || elapsed >= .6f) return 0;
        float t = Math.Min(1, Math.Min((elapsed - .1f) / .13f, (.6f - elapsed) / .23f));
        return t * t * (3 - 2 * t);
    }
}
