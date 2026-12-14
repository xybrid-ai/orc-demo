using System;
using UnityEngine;

// The outcome's cinematic lettering for ExperienceDirector (docs/entry.md, docs/defeat.md): ACCESS GRANTED as the gate
// opens, ACCESS DENIED after a calm refusal, THROWN OUT on the defeat card. Pure, like RoadApproach: the director shows
// a kind and advances the clock, and Alpha is the lettering's opacity. Admission fades in, holds and fades away (it
// never waits for the player); the losing headings fade in and stay until Clear (a restart or Try again).
public sealed class OutcomeLettering
{
    public enum Kind { None, Granted, Denied, ThrownOut }

    [Serializable]
    public sealed class Settings
    {
        [Tooltip("Fade in, in seconds. Admission then holds for holdSeconds and fades away over fadeOutSeconds; the losing headings stay.")]
        public float fadeInSeconds = 1, holdSeconds = 1.5f, fadeOutSeconds = 1;
    }

    public Settings Timing { get; }
    public Kind Current { get; private set; }
    public float Seconds { get; private set; }

    public OutcomeLettering(Settings settings) { Timing = settings ?? new Settings(); }

    // Denied and ThrownOut stay with their explanation and Try again; Granted passes.
    public bool Lingers => Current == Kind.Denied || Current == Kind.ThrownOut;
    public float FadeIn => Mathf.Max(.01f, Timing.fadeInSeconds);
    public float FadeOut => Mathf.Max(.01f, Timing.fadeOutSeconds);
    // Admission's whole life: fade in, hold and fade out.
    public float GrantedSeconds => FadeIn + Mathf.Max(0, Timing.holdSeconds) + FadeOut;
    public float Alpha
    {
        get
        {
            if (Current == Kind.None) return 0;
            float shown = Mathf.Clamp01(Seconds / FadeIn);
            if (!Lingers) shown = Mathf.Min(shown, 1 - Mathf.Clamp01((Seconds - FadeIn - Mathf.Max(0, Timing.holdSeconds)) / FadeOut));
            return shown * shown * (3 - 2 * shown);
        }
    }

    public void Show(Kind kind) { Current = kind; Seconds = 0; }
    public void Clear() { Current = Kind.None; Seconds = 0; }

    // Admission is cleared once it has faded away.
    public void Advance(float seconds)
    {
        if (Current == Kind.None) return;
        Seconds += Mathf.Max(0, seconds);
        if (!Lingers && Seconds >= GrantedSeconds) Clear();
    }
}
