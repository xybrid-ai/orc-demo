using System;
using UnityEngine;

// The title's clock and camera for ExperienceDirector (docs/approach.md): a distant, slowly drifting view of the camp
// at night under "NIGHT WATCH" and Start, then the move down the road into the approach's first pose. Pure, like
// RoadApproach: it reads no scene and no clock of its own. Stages:
//   Showing  the view drifts (layered slow sines, well under a metre and a degree) while the lettering fades in after
//            the fade from black; it holds until Leave (Start or Enter);
//   Leaving  the lettering fades out while the camera eases in and out from the drifting view to the target pose,
//            the drift fading with it, so the first frame is the view as it stood and the last is exactly the target;
//   Done     the camera is on the target; the director hands it to the road approach.
public sealed class TitleShot
{
    public enum Stage { Showing, Leaving, Done }

    [Serializable]
    public sealed class Settings
    {
        [Tooltip("The fade from black into the title; the lettering and Start then fade in letteringDelay seconds in, over letteringSeconds.")]
        public float fadeInSeconds = 1.6f, letteringDelay = .6f, letteringSeconds = 1.4f;
        [Tooltip("After Start: the lettering's fade out, and the camera's eased move from the title into the road approach's first pose, in seconds.")]
        public float fadeOutSeconds = .8f, transitionSeconds = 3;
        [Tooltip("The drift: at most this many metres of sway, rise and dolly and degrees of yaw and pitch, layered over periods from about half to 1.3 times driftPeriod seconds.")]
        public float driftMeters = .35f, driftDegrees = .5f, driftPeriod = 30;
    }

    // World-space view: where the camera stands and the point it looks at; back runs along the road away from the
    // gate and side across it (both horizontal, unit length), for the drift.
    public struct Route { public Vector3 position, lookAt, back, side; public float fieldOfView; }
    // focusDistance: to the point the gaze is on, for depth of field (TrolaAtmosphere focuses there).
    public struct Pose { public Vector3 position; public Quaternion rotation; public float fieldOfView, focusDistance; }

    public Settings Timing { get; }
    public Route Path { get; }
    public Stage Current { get; private set; } = Stage.Showing;
    public float StageSeconds { get; private set; }
    // Seconds since the title appeared: the drift's clock, which keeps running through Leaving.
    public float Clock { get; private set; }
    private Vector3 toPosition, toLook;
    private float toFieldOfView, toFocus, leftAlpha;

    public TitleShot(Settings settings, Route route)
    {
        Timing = settings ?? new Settings(); Path = route;
    }

    public float TransitionSeconds => Mathf.Max(.1f, Timing.transitionSeconds);
    // The move's eased progress: 0 on the title, 1 on the target.
    public float Progress => Current == Stage.Showing ? 0 : Current == Stage.Leaving ? Smooth(StageSeconds / TransitionSeconds) : 1;
    // The title's share of the picture and the mix (CampSoundscape's title mix): 1 on the title, eased to 0 by the move.
    public float Weight => 1 - Progress;
    // The lettering and Start button's opacity.
    public float InterfaceAlpha => Current == Stage.Showing ? Shown
        : Current == Stage.Leaving ? leftAlpha * (1 - Smooth(StageSeconds / Mathf.Max(.01f, Timing.fadeOutSeconds))) : 0;
    private float Shown => Smooth((Clock - Timing.letteringDelay) / Mathf.Max(.01f, Timing.letteringSeconds));

    // Start: move to this pose (the road approach's first: its start, looking at lookAt). Once only; false otherwise.
    public bool Leave(Vector3 position, Vector3 lookAt, float fieldOfView, float focusDistance)
    {
        if (Current != Stage.Showing) return false;
        toPosition = position; toLook = lookAt; toFieldOfView = fieldOfView > 0 ? fieldOfView : Path.fieldOfView;
        toFocus = Mathf.Max(.5f, focusDistance);
        leftAlpha = Shown;
        Current = Stage.Leaving; StageSeconds = 0;
        return true;
    }

    // Advances the clock. True on the step the move reaches the target (Done).
    public bool Advance(float seconds)
    {
        if (Current == Stage.Done) return false;
        float step = Mathf.Max(0, seconds);
        Clock += step; StageSeconds += step;
        if (Current != Stage.Leaving || StageSeconds < TransitionSeconds) return false;
        Current = Stage.Done; StageSeconds = 0;
        return true;
    }

    public Pose Evaluate()
    {
        var p = Path;
        float e = Progress, still = 1 - e; // The drift fades as the camera leaves.
        float period = Mathf.Max(1, Timing.driftPeriod), m = Timing.driftMeters, d = Timing.driftDegrees, t = Clock;
        float Wave(float share, float phase) => Mathf.Sin(2 * Mathf.PI * t / (period * share) + phase);
        // Sway across the road, a slow rise and fall, and a dolly along it; incommensurate periods, so it never repeats.
        Vector3 drift = p.side * (m * (.7f * Wave(1, 0) + .3f * Wave(.57f, 1.3f)))
            + Vector3.up * (m * .35f * Wave(.77f, .7f)) + p.back * (m * 1.1f * Wave(1.27f, 2.1f));
        float yaw = d * (.75f * Wave(.93f, .4f) + .25f * Wave(.53f, 2.6f)), pitch = d * .4f * Wave(.67f, 1.9f);
        Vector3 position = Vector3.Lerp(p.position + drift * still, toPosition, e);
        Vector3 look = Vector3.Lerp(p.lookAt, toLook, e);
        Vector3 forward = look - position;
        if (forward.sqrMagnitude < 1e-6f) forward = -p.back;
        if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
        var rotation = Quaternion.LookRotation(forward.normalized, Vector3.up) * Quaternion.Euler(pitch * still, yaw * still, 0);
        float focus = Mathf.Max(.5f, Vector3.Distance(p.position, p.lookAt));
        return new Pose
        {
            position = position, rotation = rotation,
            fieldOfView = Mathf.Lerp(p.fieldOfView, Current == Stage.Showing ? p.fieldOfView : toFieldOfView, e),
            focusDistance = Mathf.Lerp(focus, Current == Stage.Showing ? focus : toFocus, e)
        };
    }

    private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
}
