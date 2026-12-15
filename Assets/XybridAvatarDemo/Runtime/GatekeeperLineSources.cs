using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PerformanceBeat = GatekeeperScenario.PerformanceBeat;

// The composition root is the only place selecting or switching concrete sources.
public static class GatekeeperLineSources
{
    // Default free talk is authored. Keep the historical writer available only when explicitly selected.
    public static bool UsesGemma
    {
        get
        {
#if XYBRID_GEMMA3_TRIAL
            return true;
#else
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-xybridWriter");
            return at >= 0 && at + 1 < args.Length && string.Equals(args[at + 1], "gemma", StringComparison.OrdinalIgnoreCase);
#endif
        }
    }
    public static GatekeeperNpcModel PrepareWriter(GatekeeperScenario scenario) =>
        !scenario.debugUsePlaceholderReplies && UsesGemma ? GatekeeperNpcModel.Prepare(scenario) : null;
    public static bool ValidateScenario(GatekeeperScenario scenario, out string error)
    {
        if (!scenario.debugStartInFreeForm) return scenario.Validate(out error);
        foreach (GatekeeperMood mood in Enum.GetValues(typeof(GatekeeperMood)))
            if (scenario.Voice(mood) == null) { error = "Provide all existing voice profiles."; return false; }
        error = null; return true;
    }
    public static IGatekeeperLineSource Create(GatekeeperScenario scenario, int assignedNameIndex, out GatekeeperConversationState state)
    {
        bool bounded = scenario.authoredConversation || scenario.debugStartInFreeForm;
        state = new GatekeeperConversationState(new GatekeeperEncounter(bounded ? 3 : scenario.initialPatience, bounded ? 5 : scenario.maxTurns, bounded), assignedNameIndex);
        if (!scenario.debugUsePlaceholderReplies) GatekeeperDecisionService.Prepare(); // Connects during the authored intro, without loading a writer.
        if (scenario.authoredConversation && scenario.nightWatchSource != null && !scenario.debugStartInFreeForm)
            return new NightWatchLineSource(scenario, state);
        var model = PrepareWriter(scenario);
        if (scenario.debugStartInFreeForm) { state.GateOpenRequested = true; return FreeForm(scenario, model); }
        // In LLM mode the writer also words in-world off-topic answers spoken at the buttons (null by default).
        IGatekeeperLineSource first = scenario.authoredConversation
            ? new AuthoredGatekeeperLineSource(scenario, state, model)
            : new IntentGatekeeperLineSource(scenario);
        return new Session(first, scenario, model);
    }
    // The first line a new authored encounter speaks (its opening challenge), read from a throwaway source so the real one is
    // untouched; null when the start is not an immediate authored line. Only used to voice it early (PrepareOpening).
    public static string OpeningText(GatekeeperScenario scenario, GatekeeperEncounter encounter)
    {
        if (scenario == null || encounter == null || !scenario.authoredConversation || scenario.debugStartInFreeForm) return null;
        if (scenario.nightWatchSource != null) return scenario.ReadNightWatch().Opening.ask;
        try
        {
            var state = new GatekeeperConversationState(new GatekeeperEncounter(encounter.Patience, 5, true));
            var first = new AuthoredGatekeeperLineSource(scenario, state).NextLineAsync(state, new GatekeeperPlayerInput(GatekeeperInputKind.Start), CancellationToken.None);
            var line = first.Status == TaskStatus.RanToCompletion ? first.Result : null;
            return line == null || GatekeeperNames.HasSlots(line.text) ? null : line.text;
        }
        catch (Exception) { return null; } // Voicing early is an optimisation; the line still prepares when spoken.
    }
    private sealed class Session : IGatekeeperLineSource
    {
        private IGatekeeperLineSource active;
        private readonly GatekeeperScenario scenario;
        private readonly GatekeeperNpcModel model;
        public Session(IGatekeeperLineSource first, GatekeeperScenario scenario, GatekeeperNpcModel model) { active = first; this.scenario = scenario; this.model = model; }
        public GatekeeperPresentation Presentation => active.Presentation;
        public IEnumerable<GatekeeperScenario.Line> AnticipatedLines => active.AnticipatedLines;
        public Task<GatekeeperScenario.Line> NextLineAsync(GatekeeperConversationState state, GatekeeperPlayerInput input, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (input.Kind == GatekeeperInputKind.GateOpened && active.Presentation.AwaitGate)
            {
                active = FreeForm(scenario, model);
                input = new GatekeeperPlayerInput(GatekeeperInputKind.Start);
            }
            return active.NextLineAsync(state, input, cancellation);
        }
    }
    private static IGatekeeperLineSource FreeForm(GatekeeperScenario scenario, GatekeeperNpcModel model) => scenario.debugUsePlaceholderReplies
        ? (IGatekeeperLineSource)new PlaceholderGatekeeperLineSource() : new FreeFormGatekeeperLineSource(scenario, model, false, GatekeeperDecisionService.Prepare());
    // Both openings start with a command, tighten on the warning and end on a question.
    // Keep the utterance intact so the prepared voice and phrase onsets still match.
    internal const float ChallengeIntensity = .78f;
    internal static GatekeeperScenario.Line Challenge(GatekeeperScenario.Line line)
    {
        var phrases = GatekeeperSubtitleTiming.Phrases(line.text);
        if (phrases.Count < 2) return line;
        line.beats = new List<PerformanceBeat> { new PerformanceBeat(0, line.emotion, line.intensity, "") };
        if (phrases.Count > 2) line.beats.Add(new PerformanceBeat(phrases[1].start, "menace", 1, ""));
        line.beats.Add(new PerformanceBeat(phrases[phrases.Count - 1].start, "suspicion", .82f, ""));
        return line;
    }
    public static GatekeeperScenario.Line Resolve(GatekeeperScenario.Line original, GatekeeperEncounter encounter, bool forceLive = false)
    {
        bool live = forceLive || GatekeeperNames.HasSlots(original.text);
        var line = new GatekeeperScenario.Line
        {
            id = original.id, text = encounter.Resolve(original.text), emotion = original.emotion,
            intensity = original.intensity, patience_delta = original.patience_delta, ends_scene = original.ends_scene,
            recordedMood = original.recordedMood, delivery = original.delivery,
            audio = live ? null : original.audio, mouthCues = live ? null : original.mouthCues
        };
        if (line.id == "name-ask")
        {
            line.emotion = "menace";
            line.intensity = ChallengeIntensity;
            return Challenge(line);
        }
        // The short "Ha!" gets its own opening gesture. Preserve the line's
        // original delivery for the voice and let the face relax as the next phrase starts.
        if (line.id == "like-laugh" || line.id == "flatter-reply-high" || line.id == "camp-reply-high")
        {
            var phrases = GatekeeperSubtitleTiming.Phrases(line.text);
            if (phrases.Count > 1)
                line.beats = new List<PerformanceBeat>
                {
                    new PerformanceBeat(0, line.emotion, line.intensity, "laugh"),
                    new PerformanceBeat(phrases[1].start, line.emotion, line.intensity, "")
                };
        }
        else if (line.id == "like-invite")
        {
            // Admitting someone is routine. Save the smile for the offer of a seat at his fire.
            // Work backwards from the end so a traveller's name can't trigger either change.
            int offer = line.text.LastIndexOf("and you can sit", StringComparison.OrdinalIgnoreCase);
            int aside = line.text.LastIndexOf("Just this once", StringComparison.OrdinalIgnoreCase);
            if (offer > 0 && aside > offer)
                line.beats = new List<PerformanceBeat>
                {
                    new PerformanceBeat(0, line.emotion, .12f, ""),
                    new PerformanceBeat(offer, line.emotion, .85f, ""),
                    new PerformanceBeat(aside, line.emotion, .39f, "")
                };
        }
        return line;
    }
    // One utterance from a reply and the question it leads into: one synthesis, one clip, one subtitle.
    // The reply owns the voice. Keep both performances at their resolved text boundaries.
    public static GatekeeperScenario.Line Join(GatekeeperScenario.Line reply, GatekeeperScenario.Line prompt)
    {
        // An authored trailing comma carries the reply into its checkpoint's "So" or "Right".
        // Keep all other prompt openings intact, including names and "I".
        string promptText = prompt.text;
        if (reply.text.EndsWith(",", StringComparison.Ordinal)
            && (promptText.StartsWith("So,", StringComparison.Ordinal) || promptText.StartsWith("Right,", StringComparison.Ordinal)))
            promptText = char.ToLowerInvariant(promptText[0]) + promptText.Substring(1);
        var joined = new GatekeeperScenario.Line
        {
            id = reply.id + "+" + prompt.id, text = reply.text + " " + promptText, emotion = reply.emotion, intensity = reply.intensity,
            patience_delta = reply.patience_delta + prompt.patience_delta, ends_scene = prompt.ends_scene, recordedMood = reply.recordedMood, delivery = reply.delivery,
            beats = new List<PerformanceBeat>()
        };
        Append(reply, 0);
        Append(prompt, reply.text.Length + 1);
        return joined;

        void Append(GatekeeperScenario.Line part, int offset)
        {
            if (part.beats == null)
                joined.beats.Add(new PerformanceBeat(offset, part.emotion, part.intensity, part.delivery));
            else foreach (var beat in part.beats)
                joined.beats.Add(new PerformanceBeat(offset + beat.start, beat.emotion, beat.intensity, beat.delivery));
        }
    }
    public static void ValidateOutput(GatekeeperScenario.Line line)
    {
        if (line == null || string.IsNullOrWhiteSpace(line.text) || string.IsNullOrWhiteSpace(line.emotion)
            || float.IsNaN(line.intensity) || float.IsInfinity(line.intensity) || line.intensity < 0 || line.intensity > 1 || line.patience_delta < -5 || line.patience_delta > 5)
            throw new InvalidOperationException("Line source returned invalid text, emotion, intensity or patience_delta.");
    }
}
