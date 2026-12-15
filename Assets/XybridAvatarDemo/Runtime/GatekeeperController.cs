using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// Performs the line-source contract. It never reads nodes or concrete source types.
// A voice failure never stops the conversation: a line with no voice is held on screen as a
// subtitle, a line with audio but no lip sync plays with a loudness-driven jaw, and both are
// logged as "[Gatekeeper voice]" warnings. VoiceFailed is only for errors with no line to show
// (missing scene wiring, an invalid scenario, a line source that fails or times out).
public sealed class GatekeeperController : MonoBehaviour
{
    public enum Phase { Inactive, Speaking, AwaitingInput, Ended, AwaitingName, PreparingSpeech, VoiceFailed, AwaitingBusiness, PreparingLine, GateOpening }
    public enum VoiceFallback { None, LoudnessJaw, SubtitleOnly, Pronunciation }
    public GatekeeperScenario scenario;
    public XybridAvatarPlayer character;
    public GatekeeperLiveSpeech liveSpeech;
    public bool autoStart = true;
    public float lineSourceTimeout = 45;
    [Tooltip("A line without a voice stays on screen for base + characters / rate seconds, within the minimum and maximum.")]
    public float subtitleHoldBase = 1.2f, subtitleCharactersPerSecond = 15, subtitleHoldMinimum = 2.5f, subtitleHoldMaximum = 8;
    public event Action Changed;
    public event Action<int, int> PatienceChanged;
    // Performance hooks: the resolved line as it starts playing, a player interruption, a restart.
    public event Action<GatekeeperScenario.Line> LineStarted;
    public event Action Interrupted;
    public event Action Restarted;
    // Where the wait before each line's first audio went; raised once the audio starts (or the subtitle, without a voice).
    public event Action<GatekeeperLineTiming> TimingRecorded;
    // A player choice (clicked or spoken), typed text (direct or queued), interruption, or a spoken answer that picked no
    // button (Neutral, OffTopic, OutOfWorld, Unclear), raised before the controller acts on it. Label: the choice label, the typed
    // text, "" for an interruption, or the spoken words. Subscribers must not drive the controller.
    public event Action<GatekeeperInputKind, string> PlayerActed;
    // The player's own words while PlayerActed reports a spoken choice (ChooseSpoken); null otherwise.
    public string SpokenWords { get; private set; }
    public GatekeeperLineTiming LastTiming { get; private set; }
    public sealed class DebugLine
    {
        public GatekeeperScenario.Line line;
        public int patienceBefore, patienceAfter;
        public GatekeeperLiveSpeech.Generated voice;
        public string voiceError;
    }
    public readonly List<DebugLine> DebugLines = new List<DebugLine>();
    private DebugLine debugLine;
    public void DebugFreeForm(string name, string business, string approaches, GatekeeperOutcome ending, int patience)
    {
        var encounter = new GatekeeperEncounter(Mathf.Clamp(patience, 0, 5), 5, true);
        encounter.CaptureName(name, scenario.nameBlocklist, "Mira");
        encounter.CaptureBusiness(business, scenario.nameBlocklist);
        encounter.FinishStory(ending);
        var state = new GatekeeperConversationState(encounter) { GateOpenRequested = ending == GatekeeperOutcome.Passed || ending == GatekeeperOutcome.Liked };
        foreach (var approach in (approaches ?? "").Split(',')) if (!string.IsNullOrWhiteSpace(approach)) state.RecordApproach(approach.Trim());
        IGatekeeperLineSource next = scenario.debugUsePlaceholderReplies ? (IGatekeeperLineSource)new PlaceholderGatekeeperLineSource(true)
            : new FreeFormGatekeeperLineSource(scenario, GatekeeperLineSources.PrepareWriter(scenario), true, GatekeeperDecisionService.Prepare());
        UseLineSource(next, state);
    }
    private IGatekeeperLineSource source;
    private GatekeeperConversationState conversation;
    private GatekeeperEncounter Encounter => conversation?.Encounter;
    private static readonly GatekeeperPresentation EmptyPrompt = new GatekeeperPresentation();
    public GatekeeperPresentation Prompt => source?.Presentation ?? EmptyPrompt;
    public bool IsReaction => Prompt.IsReaction;
    public bool IsInterruptionReaction => Prompt.ProtectedReaction;
    public bool AcceptsText => IsWaiting && Prompt.InputSlot != GatekeeperInputSlot.None && !IsSettling && !EntryRequested;
    [NonSerialized] private string queuedReply;
    public bool HasQueuedReply => !string.IsNullOrWhiteSpace(queuedReply);
    public string QueuedReplyText => queuedReply ?? "";
    // A persistent free-form field remains editable during voice preparation/playback.
    // Accept one reply without interrupting any clause; the performer submits it after
    // the current line finishes, provided the encounter has not ended.
    private bool CanQueueReply => !HasQueuedReply && !EntryRequested && Prompt.PersistentText && Prompt.InputSlot == GatekeeperInputSlot.Reply
        && Patience > 0 && CurrentLine != null && !CurrentLine.ends_scene
        && (State == Phase.PreparingSpeech || State == Phase.Speaking);
    public bool CanSubmitText => !HasQueuedReply && !IsSettling && (AcceptsText || CanQueueReply);
    public bool GateOpenRequested => conversation?.GateOpenRequested ?? false;
    public bool IsWaitingForGate => State == Phase.GateOpening;
    // Entering the camp (docs/entry.md). After admission, with both doors fully open, free talk offers an explicit entry:
    // the Enter camp button (RequestEntry) or words that say so (read by the line source). A request while Trola is
    // speaking lets him finish; either way answers lock, he gives his send-off, and the encounter ends Entered.
    public bool GateOpen => conversation?.GateOpen ?? false;
    public bool EntryRequested { get; private set; }
    public bool IsEntering => EntryRequested || Prompt.Entering || Ending == GatekeeperEnding.Entered;
    public bool CanEnter => source != null && !suspended && !IsSettling && !IsOpening && !IsEntering && Prompt.CanEnter && GateOpen
        && (Encounter?.Admitted ?? false) && Patience > 0 && State != Phase.Ended && State != Phase.VoiceFailed && State != Phase.GateOpening;
    public bool RequestEntry()
    {
        if (!CanEnter) return false;
        EntryRequested = true; queuedReply = null;
        RaisePlayerActed(GatekeeperInputKind.Enter, "");
        if (IsWaiting) Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Enter));
        else Changed?.Invoke(); // He finishes what he is saying; Perform takes the entry at the next wait.
        return true;
    }
    public IReadOnlyList<GatekeeperChoice> CurrentChoices => Prompt.Choices;
    // Choices are live while he waits, and through an idle taunt at a choice checkpoint (the source sets
    // TauntKeepsChoices): a click during the taunt is the choice, never an interruption and never lost.
    public bool AcceptsChoice => source != null && !IsSettling && !EntryRequested && CurrentChoices.Count > 0 && (State == Phase.AwaitingInput
        || performing == GatekeeperInputKind.Idle && Prompt.TauntKeepsChoices
           && (State == Phase.Inactive || State == Phase.PreparingLine || State == Phase.PreparingSpeech || State == Phase.Speaking));
    private GatekeeperInputKind performing = GatekeeperInputKind.Start; // The input the current performance answers; set before its first Changed.
    public GatekeeperConversationSnapshot Conversation => conversation?.Snapshot();
    public string Business => Encounter?.Business ?? "";
    public bool BusinessWasAssigned => Encounter?.BusinessWasAssigned ?? false;
    public Phase State { get; private set; }
    private float phaseStartedAt;
    public float PhaseElapsed => Mathf.Max(0, Time.realtimeSinceStartup - phaseStartedAt);
    public int SpeechStartedFrame { get; private set; } = -1;
    public string CurrentText { get; private set; } = "";
    // Subtitle reveal (GatekeeperView, docs/subtitles.md): how many phrases of CurrentText the voice has reached and the
    // newest one's fade-in (0-1); int.MaxValue shows the whole line. A line shows its first phrase until its voice starts,
    // then follows its clip; once the line is no longer playing (finished, skipped, no voice) it shows whole. It never
    // shrinks within a line, so an interrupted line keeps only what was heard until the next line replaces it.
    public int RevealedPhrases(out float newestAlpha)
    {
        bool whole = revealed == int.MaxValue || IsPreparedReaction;
        newestAlpha = whole ? 1 : revealAlpha;
        return whole ? int.MaxValue : revealed;
    }
    // A phrase shows 100 ms before its onset (the onset is where speech resumes; a pause before a sentence lasts 190-440
    // ms, a comma's can be shorter, so its phrase may show just before that pause), then fades in over 150 ms, in clip time.
    public const float RevealLeadSeconds = .1f, RevealFadeSeconds = .15f;
    private int revealed = int.MaxValue;
    private float revealAlpha = 1;
    private int[] revealClauses; // ClauseStarts while the line plays clause by clause; null for one clip per line
    public string CurrentLineId { get; private set; } = "";
    public GatekeeperScenario.Line CurrentLine { get; private set; }
    private List<(int start, int length)> performancePhrases;
    private int performanceClause;

    // Beat numbers are local to this utterance. A change can affect only delivery, as a laugh subsides.
    public void GetPerformance(out string emotion, out float intensity, out string delivery, out int beat)
    {
        var line = CurrentLine;
        var beats = line?.beats;
        beat = 0;
        if (beats != null && beats.Count > 0)
        {
            while (beat + 1 < beats.Count && ReachedText(beats[beat + 1].start)) beat++;
            var active = beats[beat];
            emotion = active.emotion; intensity = active.intensity; delivery = active.delivery;
        }
        else
        {
            emotion = line?.emotion; intensity = line?.intensity ?? 0; delivery = line?.delivery;
        }
        if (IsPreparedReaction) delivery = "";
    }

    // Follow the playing clip, independent of subtitle fade/visibility. Exact at phrase starts;
    // interpolate a gesture inside a phrase (e.g. a player's name) between the adjacent onsets.
    public bool ReachedText(int index, float leadSeconds = 0)
    {
        if (State != Phase.Speaking || IsPreparedReaction || index < 0 || index >= CurrentText.Length) return false;
        if (index == 0) return true;
        float share = index / (float)CurrentText.Length;
        if (IsSilentLine) return PhaseElapsed + leadSeconds >= Mathf.Max(.35f, share * CurrentLineSeconds);
        var output = character.speech;
        if (output == null || output.clip == null) return false;
        var clip = output.clip;
        float played = output.timeSamples + leadSeconds * clip.frequency;
        if (LastGenerated?.stream != null) return played >= share * ReadableSeconds(CurrentText) * clip.frequency;

        var onsets = LastGenerated?.phraseOnsets;
        if (revealClauses == null && onsets == null) return played >= share * clip.samples;
        var spans = performancePhrases ??= GatekeeperSubtitleTiming.Phrases(CurrentText);
        if (revealClauses != null)
        {
            // A complete Kitten clause starts a fresh sample clock. Never anticipate a later
            // clause while the current one plays or while the next clip is being prepared.
            int previous = performanceClause == 0 ? 0 : revealClauses[performanceClause - 1];
            int through = revealClauses[performanceClause];
            int from = previous < spans.Count ? spans[previous].start : CurrentText.Length;
            int until = through < spans.Count ? spans[through].start : CurrentText.Length;
            if (index < from) return true;
            return index < until && played >= Mathf.InverseLerp(from, until, index) * clip.samples;
        }
        if (onsets.Length != spans.Count - 1) return played >= share * clip.samples;
        int phrase = 0;
        while (phrase + 1 < spans.Count && spans[phrase + 1].start <= index) phrase++;
        int start = phrase == 0 ? 0 : onsets[phrase - 1];
        int end = phrase < onsets.Length ? onsets[phrase] : clip.samples;
        var span = spans[phrase];
        return played >= Mathf.Lerp(start, end, (index - span.start) / (float)span.length);
    }

    public bool IsWaitingForPlayer => IsWaiting;
    // Seconds into the current waiting period (holds excluded); 0 while he speaks. Under a reminder schedule the period
    // runs on through a reminder's playback, so this is measured from the hand-back, not from the last reminder.
    public float IdleElapsed => IsWaiting ? IdleNow - idleSince : 0;
    // When the next taunt or reminder is due, in IdleElapsed seconds, for the performer's restlessness. A spent reminder
    // schedule keeps its last time, so he stays restless through the silence that follows.
    public float IdleTauntSeconds
    {
        get
        {
            var schedule = Prompt.IdleReminders;
            if (schedule == null) return Prompt.IdleSeconds;
            float next = NextReminderSeconds;
            return next >= 0 ? next : schedule.Count > 0 ? schedule[schedule.Count - 1] : 0;
        }
    }
    // Idle reminders (GatekeeperPresentation.IdleReminders, docs/night-watch.md#waiting): how many this waiting period has
    // had, when the next is due in IdleElapsed seconds (-1: none left, or no schedule), and which one is being prepared or
    // spoken now (0 the first; -1 while he waits or performs anything else).
    public int RemindersGiven { get; private set; }
    public float NextReminderSeconds => GatekeeperIdleReminders.Next(Prompt.IdleReminders, RemindersGiven);
    public int ReminderPlaying => IsWaiting ? -1 : performingReminder;
    private int performingReminder = -1; // The reminder the current (or, while waiting, the last) performance answers.
    public bool IsSuspended => suspended;
    public GatekeeperMood Mood => Encounter?.Mood ?? GatekeeperMood.Bored;
    public GatekeeperOutcome Outcome => Encounter?.Outcome ?? GatekeeperOutcome.Playing;
    // How it ended, alongside Outcome: Entered, a calm Refused, Expelled or Departed; None while it goes on.
    public GatekeeperEnding Ending => Encounter?.Ending ?? GatekeeperEnding.None;
    public int Patience => Encounter?.Patience ?? 0;
    public int Turns => Encounter?.Turns ?? 0;
    public string PlayerName => Encounter?.PlayerName ?? "";
    public string MangledName => Encounter?.MangledName ?? "";
    public bool NameWasAssigned => Encounter?.NameWasAssigned ?? false;
    public GatekeeperNameReading NameReading => Encounter?.NameReading ?? GatekeeperNameReading.Empty;
    public bool HasPendingOffer => Encounter?.HasPendingOffer ?? false;
    public bool CurrentWasLive { get; private set; }
    public GatekeeperLiveSpeech.Generated LastGenerated { get; private set; }
    public float PlaybackPreparationSeconds { get; private set; }
    // How the current line is delivered when its voice failed, and the last failure logged.
    public VoiceFallback CurrentFallback { get; private set; }
    public bool IsSilentLine { get; private set; }
    public float CurrentLineSeconds { get; private set; }
    public string LastVoiceFailure { get; private set; } = "";
    public int VoiceFailureCount { get; private set; }
    public float ReadableSeconds(string text) =>
        Mathf.Clamp(subtitleHoldBase + (text ?? "").Length / Mathf.Max(1, subtitleCharactersPerSecond), subtitleHoldMinimum, subtitleHoldMaximum);
    private float idleSince;
    // Owner-keyed holds freeze (never reset) the idle-taunt clock: the restlessness and reminders pause, and on the last
    // release the clock resumes where it stopped. Holds never block Choose, Submit or Interrupt. Holders: Vesper's advice,
    // the hint preview and recall (GatekeeperView), recording, transcription and a spoken answer (PlayerVoiceInput).
    private readonly Dictionary<object, float> idleHolds = new Dictionary<object, float>();
    private float idleHeldAt;
    private const float MaxIdleHoldSeconds = 20;
    private float IdleNow => idleHolds.Count > 0 ? idleHeldAt : Time.realtimeSinceStartup;
    public bool IsIdleHeld => idleHolds.Count > 0;
    // Active owners renew their lease each frame. Holding Tab can legitimately last longer than the watchdog.
    public void HoldIdle(object owner)
    {
        if (owner == null) return;
        if (idleHolds.Count == 0) idleHeldAt = Time.realtimeSinceStartup;
        idleHolds[owner] = Time.realtimeSinceStartup;
    }
    public void ReleaseIdle(object owner) { if (owner != null && idleHolds.Remove(owner) && idleHolds.Count == 0) idleSince += Time.realtimeSinceStartup - idleHeldAt; }
    private void ClearIdleHolds() { if (idleHolds.Count == 0) return; idleSince += Time.realtimeSinceStartup - idleHeldAt; idleHolds.Clear(); }
    private void EndReminders() { RemindersGiven = 0; performingReminder = -1; }
    // Each subscriber runs in isolation: a failing one is logged and never stops the input or the others.
    private void RaisePlayerActed(GatekeeperInputKind kind, string label)
    {
        var handlers = PlayerActed; if (handlers == null) return;
        foreach (Action<GatekeeperInputKind, string> handler in handlers.GetInvocationList())
            try { handler(kind, label ?? ""); } catch (Exception error) { Debug.LogException(error, this); }
    }
    private Coroutine performance;
    private int revision;
    private bool gateReady, suspended, holdSkipped;
    private CancellationTokenSource requestCancellation = new CancellationTokenSource();
    private readonly List<Task<GatekeeperLiveSpeech.Generated>> prefetch = new List<Task<GatekeeperLiveSpeech.Generated>>();
    // GatekeeperLineTiming.Now stamps: what started the wait for the next line, the line request, the line.
    private long triggerAt, lineRequestedAt, lineReadyAt;
    private string trigger = "";
    private GatekeeperReactions reactions;
    private long reactionFirstAt, reactionPlayAt;
    private string reactionId = "";
    public bool IsPreparedReaction { get; private set; }
    private float reactionStarted;
    public int PreparedReactionCount => reactions?.Count ?? 0;
    private void Awake()
    {
        reactions = new GatekeeperReactions();
        if (GatekeeperLineSources.UsesGemma) UseLegacyConversation();
    }

    // The writer trial and original voice self-tests exercise name capture and free talk.
    // Select their script on a private copy so the scene's next run still starts on night watch.
    internal void UseLegacyConversation()
    {
        if (scenario == null || !scenario.authoredConversation || scenario.nightWatchSource == null) return;
        scenario = Instantiate(scenario);
        scenario.nightWatchSource = null;
        scenario.captureName = true;
    }

    private IEnumerator Start()
    {
        if (!autoStart) yield break;
        int startupRevision = revision;
        yield return new WaitForSecondsRealtime(.5f);
        // A debug jump or suspension during startup owns the new conversation.
        if (autoStart && revision == startupRevision && !suspended) Restart();
    }
    public bool Restart()
    {
        if (!Reset()) return false;
        Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Start)); return true;
    }
    // The road approach (ExperienceDirector, docs/approach.md). PrepareOpening resets exactly as Restart does and starts
    // voicing the opening challenge, then waits: nothing is said, shown or accepted (State Inactive, no prompt) until
    // StartOpening speaks that line at the gate. Restart, UseLineSource, Suspend and a halt all end the opening.
    public bool IsOpening { get; private set; }
    // From StartOpening until FinishOpening the approach's camera is still settling: the challenge plays, but nothing is
    // answered, typed or interrupted yet ("settles into the close-up before the first answer").
    public bool IsSettling { get; private set; }
    // The opening line's voice is ready or has failed, or none is being prepared: the approach may start moving.
    public bool OpeningVoiceSettled => openingVoice == null || openingVoice.IsCompleted;
    private Task<GatekeeperLiveSpeech.Generated> openingVoice;
    private string openingText;
    public bool PrepareOpening()
    {
        if (!Reset()) return false;
        IsOpening = true;
        openingText = GatekeeperLineSources.OpeningText(scenario, Encounter);
        if (openingText != null)
        {
            try { openingVoice = liveSpeech.Prepare(openingText); }
            catch (Exception error) { openingVoice = null; Debug.LogWarning("[Gatekeeper voice] Opening line not prepared: " + Clause(error.Message) + ".", this); }
        }
        SetState(Phase.Inactive);
        return true;
    }
    public bool StartOpening()
    {
        if (!IsOpening || suspended) return false;
        IsOpening = false; IsSettling = true;
        // Nothing is playing or pending except the opening voice, which this first line consumes.
        Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Start), false); return true;
    }
    // The camera is in the close-up: answers (and the Interrupt button) go live, with a fresh idle clock.
    public void FinishOpening()
    {
        if (!IsSettling) return;
        IsSettling = false; NotifyActivity(); Changed?.Invoke();
    }
    private bool Reset()
    {
        if (suspended) return false;
        Cancel(); EndOpening(); EntryRequested = false;
        if (Encounter != null) Encounter.PatienceChanged -= ForwardPatience;
        if (scenario == null || character == null || liveSpeech == null)
        { Halt("Assign scenario, character and live speech."); return false; }
        if (!GatekeeperLineSources.ValidateScenario(scenario, out var error)) { Halt(error); return false; }
        liveSpeech.ResetSession(); liveSpeech.Warm(); prefetch.Clear(); LastGenerated = null; CurrentText = ""; CurrentWasLive = false; RevealWhole();
        source = GatekeeperLineSources.Create(scenario, conversation?.AssignedNameIndex ?? 0, out conversation);
        Encounter.PatienceChanged += ForwardPatience;
        PatienceChanged?.Invoke(Patience, Patience);
        CurrentLine = null; ClearIdleHolds(); EndReminders(); Restarted?.Invoke();
        return true;
    }
    private void EndOpening() { IsOpening = IsSettling = false; openingVoice = null; openingText = null; }
    // The prepared opening voice, once, for exactly the line it was prepared for; null otherwise (the line prepares its own).
    private Task<GatekeeperLiveSpeech.Generated> TakeOpeningVoice(string text)
    {
        var voice = openingVoice; bool matches = voice != null && text == openingText && !voice.IsCanceled && !voice.IsFaulted;
        openingVoice = null; openingText = null;
        return matches ? voice : null;
    }
    // Debug preview: stop the conversation without tearing down the scene; Resume restarts it.
    public void Suspend()
    {
        if (suspended) return;
        Cancel(); EndOpening(); EntryRequested = false; suspended = true; CurrentText = ""; CurrentLine = null; RevealWhole(); EndReminders();
        SetState(Phase.Inactive);
    }
    public void Resume() { if (!suspended) return; suspended = false; Restart(); }
    // Allows a third source to use the exact same performer in integration checks.
    public void UseLineSource(IGatekeeperLineSource lineSource, GatekeeperConversationState state)
    {
        if (lineSource == null || state == null) throw new ArgumentNullException();
        Cancel(); EndOpening(); EntryRequested = false; if (Encounter != null) Encounter.PatienceChanged -= ForwardPatience;
        liveSpeech.ResetSession(); prefetch.Clear();
        source = lineSource; conversation = state; Encounter.PatienceChanged += ForwardPatience;
        PatienceChanged?.Invoke(Patience, Patience);
        CurrentLine = null; ClearIdleHolds(); EndReminders(); Restarted?.Invoke();
        Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Start));
    }
    public bool Submit(string text)
    {
        if (!CanSubmitText) return false;
        if (Prompt.InputSlot == GatekeeperInputSlot.Reply && (string.IsNullOrWhiteSpace(text) || text.Length > Prompt.CharacterLimit)) return false;
        RaisePlayerActed(GatekeeperInputKind.Text, text);
        if (!AcceptsText)
        {
            queuedReply = text;
            if (State == Phase.Speaking) character.ResumePlayback();
            Changed?.Invoke();
            return true;
        }
        Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Text, text)); return true;
    }
    public bool Choose(int index)
    {
        if (!AcceptsChoice || index < 0 || index >= CurrentChoices.Count) return false;
        RaisePlayerActed(GatekeeperInputKind.Choice, CurrentChoices[index].label);
        Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Choice, SpokenWords, index)); return true;
    }
    // A button picked by voice (PlayerVoiceInput): exactly a click, with the player's words shown instead of the choice's say
    // and carried in the input's Text, so the line source records what was actually said in the history d1 reads.
    public bool ChooseSpoken(int index, string words)
    {
        SpokenWords = string.IsNullOrWhiteSpace(words) ? null : words;
        try { return Choose(index); }
        finally { SpokenWords = null; }
    }
    // Spoken at the buttons without picking one: Trola's reaction, then the same buttons (see GatekeeperInputKind).
    public bool AnswerSpoken(GatekeeperInputKind kind, string words)
    {
        if (kind != GatekeeperInputKind.OffTopic && kind != GatekeeperInputKind.OutOfWorld && kind != GatekeeperInputKind.Unclear) return false;
        if (!AcceptsChoice || suspended || string.IsNullOrWhiteSpace(words)) return false;
        RaisePlayerActed(kind, words);
        Begin(new GatekeeperPlayerInput(kind, words)); return true;
    }
    public bool AnswerSpoken(SpokenChoice answer, string words)
    {
        if (answer == null || answer.Kind == SpokenChoiceKind.Choose || !AcceptsChoice || suspended || string.IsNullOrWhiteSpace(words)) return false;
        var input = answer.ToInput(words);
        RaisePlayerActed(input.Kind, words);
        Begin(input); return true;
    }
    public void Skip()
    {
        if (IsSettling) return;
        if (Prompt.CanInterrupt) { Interrupt(); return; }
        if (State == Phase.Speaking) { character.StopSpeech(); holdSkipped = true; }
    }
    public void Interrupt()
    {
        if (source == null || State != Phase.Speaking || !Prompt.CanInterrupt || Prompt.ProtectedReaction || IsSettling || IsEntering) return;
        Interrupted?.Invoke();
        RaisePlayerActed(GatekeeperInputKind.Interrupt, "");
        Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Interrupt));
    }
    // A fresh waiting period: the idle clock restarts and so does the reminder schedule.
    public void NotifyActivity() { idleSince = IdleNow; RemindersGiven = 0; }
    // Debug and the Editor confirmation: count `seconds` more of waiting, as if the player had stood silent that long, so
    // a reminder can be reached without waiting for it. Holds still freeze the clock from there.
    // Only while he waits and nothing holds the clock; otherwise it does nothing.
    public void DebugWait(float seconds) { if (seconds > 0 && IsWaiting && !IsIdleHeld) idleSince -= seconds; }
    // GatekeeperBarrier, every frame both doors stand fully open: the encounter's gate is open (entry needs it), and a
    // wait for the gate ends.
    public void NotifyGateOpened()
    {
        if (conversation != null && conversation.GateOpenRequested && !conversation.GateOpen) { conversation.GateOpen = true; Changed?.Invoke(); }
        if (IsWaitingForGate) gateReady = true;
    }
    private bool IsWaiting => State == Phase.AwaitingInput || State == Phase.AwaitingName || State == Phase.AwaitingBusiness;
    private void ForwardPatience(int previous, int current) { PatienceChanged?.Invoke(previous, current); }
    private void Update()
    {
        // A hold its owner forgot to release must not freeze Trola for the rest of the session.
        if (idleHolds.Count > 0)
        {
            List<object> expired = null;
            foreach (var hold in idleHolds)
                if (Time.realtimeSinceStartup - hold.Value > MaxIdleHoldSeconds) (expired ??= new List<object>()).Add(hold.Key);
            if (expired != null)
            {
                Debug.LogWarning("[Gatekeeper] Releasing " + expired.Count + " idle hold(s) not renewed for " + MaxIdleHoldSeconds + " s.", this);
                foreach (var owner in expired) ReleaseIdle(owner);
            }
        }
        if (suspended || source == null || !IsWaiting || IsSettling || EntryRequested) return;
        float waited = IdleNow - idleSince;
        var schedule = Prompt.IdleReminders;
        if (schedule != null)
        {
            int due = GatekeeperIdleReminders.Due(schedule, RemindersGiven, waited);
            if (due < 0) return;
            RemindersGiven = due + 1;
            Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Idle, reminder: due));
        }
        else if (Prompt.IdleSeconds > 0 && waited >= Prompt.IdleSeconds)
            Begin(new GatekeeperPlayerInput(GatekeeperInputKind.Idle));
    }
    private void Begin(GatekeeperPlayerInput input, bool interruptSpeech = true)
    {
        MarkTrigger(input.Kind == GatekeeperInputKind.Text ? "typed input" : input.Kind == GatekeeperInputKind.Choice ? "choice"
            : input.Kind == GatekeeperInputKind.Start ? "start" : input.Kind == GatekeeperInputKind.Idle ? (input.Reminder >= 0 ? "idle reminder" : "idle taunt")
            : input.Kind == GatekeeperInputKind.Interrupt ? "interruption" : input.Kind == GatekeeperInputKind.Enter ? "entry"
            : input.Kind == GatekeeperInputKind.OffTopic || input.Kind == GatekeeperInputKind.OutOfWorld || input.Kind == GatekeeperInputKind.Unclear || input.Kind == GatekeeperInputKind.Neutral ? "spoken answer"
            : input.Kind.ToString());
        performing = input.Kind;
        // Anything but a reminder (a response, a start, an entry) begins a new reminder schedule at once.
        performingReminder = input.Kind == GatekeeperInputKind.Idle ? input.Reminder : -1;
        if (input.Kind != GatekeeperInputKind.Idle) RemindersGiven = 0;
        Cancel(interruptSpeech); SetState(Phase.Inactive);
        performance = StartCoroutine(Perform(input, revision));
    }
    private IEnumerator Perform(GatekeeperPlayerInput input, int version)
    {
        while (version == revision)
        {
            Task<GatekeeperScenario.Line> task;
            lineRequestedAt = GatekeeperLineTiming.Now;
            try
            {
                task = source.NextLineAsync(conversation, input, requestCancellation.Token);
                task.ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            }
            catch (Exception error) { Halt(error.Message); yield break; }
            float started = Time.realtimeSinceStartup;
            if (!task.IsCompleted) SetState(Phase.PreparingLine);
            while (!task.IsCompleted && version == revision)
            {
                if (Time.realtimeSinceStartup - started > lineSourceTimeout) { Halt("Line source timed out."); yield break; }
                yield return null;
            }
            if (version != revision) yield break;
            if (task.IsCanceled || task.IsFaulted) { Halt(task.Exception?.GetBaseException().Message ?? "Line request cancelled."); yield break; }
            var line = task.Result;
            lineReadyAt = GatekeeperLineTiming.Now;
            if (line == null)
            {
                if (Prompt.WaitForPrefetch && prefetch.Exists(p => !p.IsCompleted))
                {
                    // Prefetched lines that are not ready in time fall back on their own when spoken.
                    started = Time.realtimeSinceStartup;
                    float budget = liveSpeech.WaitBudget;
                    SetState(Phase.PreparingSpeech);
                    while (prefetch.Exists(p => !p.IsCompleted) && version == revision && Time.realtimeSinceStartup - started <= budget) yield return null;
                    if (version != revision) yield break;
                    if (prefetch.Exists(p => !p.IsCompleted))
                    {
                        liveSpeech.NoteTimeout();
                        Debug.LogWarning("[Gatekeeper voice] Upcoming lines are still synthesizing after " + budget.ToString("0.0") + " s; continuing without waiting.", this);
                    }
                }
                if (Prompt.AwaitGate)
                {
                    gateReady = false; SetState(Phase.GateOpening);
                    float deadline = Time.realtimeSinceStartup + 5;
                    while (!gateReady && version == revision)
                    {
                        if (Time.realtimeSinceStartup > deadline) { Halt("Gate animation did not complete."); yield break; }
                        yield return null;
                    }
                    if (version != revision) yield break;
                    MarkTrigger("gate opened");
                    input = new GatekeeperPlayerInput(GatekeeperInputKind.GateOpened); continue;
                }
                // Enter camp while he was speaking: he has finished, now the send-off (unless the turn ended the encounter).
                if (EntryRequested && !Prompt.Ended && !Prompt.Entering)
                {
                    if (Prompt.CanEnter && GateOpen && Patience > 0)
                    {
                        input = new GatekeeperPlayerInput(GatekeeperInputKind.Enter);
                        MarkTrigger("entry"); SetState(Phase.Inactive);
                        continue;
                    }
                    EntryRequested = false; // No longer possible here: the turn is the player's again.
                }
                if (HasQueuedReply && !Prompt.Ended && Prompt.InputSlot == GatekeeperInputSlot.Reply)
                {
                    input = new GatekeeperPlayerInput(GatekeeperInputKind.Text, queuedReply);
                    queuedReply = null;
                    MarkTrigger("queued typed input");
                    SetState(Phase.Inactive);
                    continue;
                }
                queuedReply = null;
                performance = null;
                SetState(Prompt.Ended ? Phase.Ended : Prompt.InputSlot == GatekeeperInputSlot.Name ? Phase.AwaitingName
                    : Prompt.InputSlot == GatekeeperInputSlot.Business ? Phase.AwaitingBusiness : Phase.AwaitingInput);
                yield break;
            }
            try { GatekeeperLineSources.ValidateOutput(line); }
            catch (Exception error) { Halt(error.Message); yield break; }
            yield return Speak(line, version);
            if (version != revision || State == Phase.VoiceFailed) yield break;
            MarkTrigger("previous line");
            if (Prompt.LineGapSeconds > 0) yield return new WaitForSecondsRealtime(Prompt.LineGapSeconds);
            input = new GatekeeperPlayerInput(GatekeeperInputKind.Continue);
        }
    }
    private IEnumerator Speak(GatekeeperScenario.Line line, int version)
    {
        SetState(Phase.Inactive);
        CurrentText = line.text; CurrentLineId = line.id; CurrentLine = line;
        performancePhrases = null; performanceClause = 0;
        CurrentWasLive = true;
        revealed = 1; revealAlpha = 1; revealClauses = null; // Its first phrase until the voice starts.
        debugLine = new DebugLine { line = line, patienceBefore = Patience, patienceAfter = Patience };
        DebugLines.Add(debugLine);
        LastGenerated = null;
        CurrentFallback = VoiceFallback.None;
        float started = Time.realtimeSinceStartup;
        Task<GatekeeperLiveSpeech.Generated> current = null;
        string failure = null;
        long voiceAt = 0, clipAt = 0, playAt = 0;
        reactionFirstAt = 0; reactionId = "";
        if (CurrentWasLive)
        {
            try { current = TakeOpeningVoice(line.text) ?? liveSpeech.Prepare(line.text, true, maxPauseMs: line.maxPauseMs); }
            catch (Exception error) { failure = "synthesis failed: " + Clause(error.Message); }
        }
        if (current != null || IsPreparedReaction)
        {
            SetState(Phase.PreparingSpeech);
        }
        if (current != null)
        {
            float budget = liveSpeech.WaitBudget;
            while (!current.IsCompleted && version == revision && Time.realtimeSinceStartup - started <= budget)
            {
                ObserveReaction();
                yield return null;
            }
            ObserveReaction();
            if (version != revision) yield break;
            voiceAt = GatekeeperLineTiming.Now;
            if (!current.IsCompleted) { liveSpeech.NoteTimeout(); failure = "synthesis timed out after " + budget.ToString("0.0") + " s"; }
            else if (current.IsFaulted || current.IsCanceled) failure = "synthesis failed: " + Clause(current.Exception?.GetBaseException().Message ?? "cancelled");
            else
            {
                try { LastGenerated = liveSpeech.Materialize(current); }
                catch (Exception error) { failure = "synthesis failed: " + Clause(error.Message); }
                clipAt = GatekeeperLineTiming.Now;
            }
        }
        if (version != revision) yield break;
        IsPreparedReaction = false;
        Encounter.ChangePatience(line.patience_delta); debugLine.patienceAfter = Patience; debugLine.voice = LastGenerated;
        // An idle reminder is not a turn: d1 (/decide, /choose) and the writer never see it in the history.
        if (performingReminder < 0) conversation.Record("Troll", line.text);
        if (failure == null)
        {
            var voice = scenario.Voice(Mood);
            float volume = line.delivery == "mutter" ? .52f : line.delivery == "quiet threat" ? .64f : line.delivery == "roar" ? 1 : voice.volume;
            character.SetAffect(voice.pitch, volume);
            playAt = GatekeeperLineTiming.Now;
            try
            {
                if (CurrentWasLive) character.PlayLine(LastGenerated.clip, LastGenerated.track, LastGenerated.stream != null);
                else character.PlayLine(line.audio, line.mouthCues);
                if (CurrentWasLive && LastGenerated.cuesMaterialized && LastGenerated.stream == null)
                    NoteCues(line);
            }
            catch (Exception error) { failure = "playback failed: " + Clause(error.Message); }
        }
        if (failure != null)
        {
            var silent = current != null && current.Status == TaskStatus.RanToCompletion ? current.Result : null;
            RecordTiming(line, silent, voiceAt, clipAt, GatekeeperLineTiming.Now, VoiceFallback.SubtitleOnly);
            yield return HoldSubtitle(line, version, started, failure); yield break;
        }
        CurrentLineSeconds = LastGenerated?.stream != null ? LastGenerated.stream.DurationSeconds : character.CurrentClip.length;
        PlaybackPreparationSeconds = Time.realtimeSinceStartup - started;
        LineStarted?.Invoke(line);
        SetState(Phase.Speaking);
        var firstClause = LastGenerated;
        int clauseCount = firstClause?.clauses?.Length ?? 1;
        if (clauseCount > 1) revealClauses = ClauseReveal(line.text, clauseCount);
        for (int clauseIndex = 0; clauseIndex < clauseCount && version == revision; clauseIndex++)
        {
            if (clauseIndex > 0)
            {
                var next = firstClause.clauses[clauseIndex];
                SetState(Phase.PreparingSpeech);
                float clauseDeadline = Time.realtimeSinceStartup + liveSpeech.WaitBudget;
                while (!next.IsCompleted && version == revision && Time.realtimeSinceStartup < clauseDeadline) yield return null;
                if (version != revision) yield break;
                if (!next.IsCompleted || next.IsCanceled || next.IsFaulted) { ReportVoiceFailure(line, "clause synthesis failed"); break; }
                LastGenerated = liveSpeech.Materialize(next);
                performanceClause = clauseIndex;
                playAt = GatekeeperLineTiming.Now;
                character.PlayLine(LastGenerated.clip, LastGenerated.track);
                CurrentFallback = VoiceFallback.None;
                if (LastGenerated.cuesMaterialized) NoteCues(line);
                CurrentLineSeconds += LastGenerated.clip.length;
                SetState(Phase.Speaking);
            }
        bool heard = false;
        GatekeeperLineTiming timing = null;
        // The AudioSource owns completion. A stale logical pause must not strand a
        // queued turn after a complete clause has stopped playing.
        while (version == revision)
        {
            if (HasQueuedReply && character.IsPlaybackPaused) character.ResumePlayback();
            if (!character.speech.isPlaying && !character.IsPlaybackPaused && !AudioListener.pause) break;
            Reveal(clauseIndex);
            if (LastGenerated?.stream != null)
            {
                CurrentLineSeconds = LastGenerated.stream.DurationSeconds;
                AudioSettings.GetDSPBufferSize(out int dspFrames, out int dspBuffers);
                double drain = (dspFrames * (double)dspBuffers / AudioSettings.outputSampleRate) + .05;
                if (LastGenerated.stream.Finished(drain))
                {
                    if (LastGenerated.stream.Failure != null) ReportVoiceFailure(line, "stream failed: " + LastGenerated.stream.Failure.Message);
                    else if (LastGenerated.stream.Outcome?.completion == SpeechCompletion.Limited) ReportVoiceFailure(line, "Kitten returned limited speech (partial audio)");
                    character.StopSpeech(); break;
                }
            }
            var output = character.speech;
            if (!heard && output != null && output.clip != null && output.timeSamples > 0)
            {
                // The mixer has already played timeSamples of the clip; date the first sample back by that much.
                heard = true;
                double played = output.timeSamples / (double)output.clip.frequency / Mathf.Max(.01f, Mathf.Abs(output.pitch));
                long firstAt = Math.Max(playAt, GatekeeperLineTiming.Now - (long)(played * System.Diagnostics.Stopwatch.Frequency));
                timing = RecordTiming(line, LastGenerated, voiceAt, clipAt, firstAt, CurrentFallback);
            }
            if (CurrentWasLive && LastGenerated != null && !LastGenerated.cuesMaterialized && LastGenerated.analysis != null && LastGenerated.analysis.IsCompleted)
            {
                if (liveSpeech.MaterializeCues(LastGenerated)) character.AttachCues(LastGenerated.clip, LastGenerated.track);
                if (LastGenerated.analysis.Status != TaskStatus.Canceled) NoteCues(line);
                if (timing != null) UpdateAnalysisTiming(timing, LastGenerated);
            }
            yield return null;
        }
        // Analysis finishing after a short clip updates debug measurements only; it must never
        // attach an old track to the next line. Playback never waits for this coroutine.
        if (timing != null && CurrentWasLive && !LastGenerated.cuesMaterialized)
            StartCoroutine(FinishAnalysisTiming(timing, LastGenerated));
        if (version == revision) character.StopSpeech();
        }
        if (version == revision) RevealWhole();
    }
    // Raises the reveal to what the clip playing now has reached: its phrase onsets (one clip per line) or its clause's
    // ClauseStarts. In clip samples, so a paused clip holds it and pitch does not matter. A clip without either (a streamed
    // line, or no onsets) shows the line whole.
    private void Reveal(int clause)
    {
        var output = character.speech; var voice = LastGenerated;
        if (revealed == int.MaxValue || output == null || voice == null || output.clip == null || output.clip != voice.clip) return;
        int rate = output.clip.frequency, played = output.timeSamples, fade = Mathf.RoundToInt(RevealFadeSeconds * rate);
        int count; float alpha;
        if (revealClauses != null) { count = revealClauses[Mathf.Min(clause, revealClauses.Length - 1)]; alpha = Mathf.Clamp01(played / (float)fade); }
        else if (voice.phraseOnsets != null && voice.stream == null)
            count = GatekeeperSubtitleTiming.Reached(voice.phraseOnsets, played, Mathf.RoundToInt(RevealLeadSeconds * rate), fade, out alpha);
        else { RevealWhole(); return; }
        if (count > revealed) { revealed = count; revealAlpha = alpha; }
        else if (count == revealed && alpha > revealAlpha) revealAlpha = alpha;
    }
    // The worker split this line with SplitClauses; null (the whole line) if that no longer gives one entry per clip.
    private static int[] ClauseReveal(string text, int clips)
    {
        try
        {
            var starts = GatekeeperSubtitleTiming.ClauseStarts(text, GatekeeperLiveSpeech.SplitClauses(text), GatekeeperSubtitleTiming.Phrases(text));
            return starts.Length == clips ? starts : null;
        }
        catch (ArgumentException) { return null; }
    }
    private void RevealWhole() { revealed = int.MaxValue; revealAlpha = 1; revealClauses = null; }
    private void ObserveReaction()
    {
        var output = character.speech;
        if (reactionFirstAt != 0 || output == null || !output.isPlaying || output.timeSamples <= 0) return;
        double played = output.timeSamples / (double)output.clip.frequency / Mathf.Max(.01f, Mathf.Abs(output.pitch));
        reactionFirstAt = Math.Max(reactionPlayAt, GatekeeperLineTiming.Now - (long)(played * System.Diagnostics.Stopwatch.Frequency))
            + (long)(GatekeeperLineTiming.FirstSoundOffset(output.clip) / Mathf.Max(.01f, Mathf.Abs(output.pitch)) * System.Diagnostics.Stopwatch.Frequency);
    }
    private bool notedPronunciation;
    private void NoteCues(GatekeeperScenario.Line line)
    {
        if (LastGenerated.track != null)
        {
            if (LastGenerated.estimatedCues)
            {
                CurrentFallback = VoiceFallback.Pronunciation;
                if (!notedPronunciation)
                    Debug.LogWarning("[Gatekeeper voice] Rhubarb could not launch. Using estimated mouth cues from the bundled pronunciation dictionary.");
                notedPronunciation = true;
            }
            return;
        }
        CurrentFallback = VoiceFallback.LoudnessJaw;
        ReportVoiceFailure(line, "lip sync failed: " + Clause(LastGenerated.lipSyncError) + ". Playing the audio with a loudness-driven jaw");
    }
    private IEnumerator FinishAnalysisTiming(GatekeeperLineTiming timing, GatekeeperLiveSpeech.Generated data)
    {
        while (!data.analysis.IsCompleted) yield return null;
        if (data.analysis.Status != TaskStatus.RanToCompletion) yield break;
        if (data.clip != null) liveSpeech.MaterializeCues(data);
        UpdateAnalysisTiming(timing, data);
    }
    private void UpdateAnalysisTiming(GatekeeperLineTiming timing, GatekeeperLiveSpeech.Generated data)
    {
        var analysis = data.analysis.Status == TaskStatus.RanToCompletion ? data.analysis.Result : null;
        if (analysis == null) return;
        timing.rawRhubarbMs = GatekeeperLineTiming.Ms(analysis.startedAt, analysis.endedAt);
        timing.cuesReadyMs = GatekeeperLineTiming.Ms(timing.triggerTimestamp, analysis.endedAt);
        timing.analysisComplete = true;
        timing.analysisError = analysis.error ?? "";
        timing.fallback = data.track == null ? "LoudnessJaw" : data.estimatedCues ? "Pronunciation" : "None";
        TimingRecorded?.Invoke(timing);
    }
    // The line performs without audio: subtitle on screen, mood and body from the performer, mouth closed.
    private IEnumerator HoldSubtitle(GatekeeperScenario.Line line, int version, float started, string failure)
    {
        character.StopSpeech();
        LastGenerated = null; CurrentFallback = VoiceFallback.SubtitleOnly; RevealWhole();
        float hold = ReadableSeconds(line.text);
        ReportVoiceFailure(line, failure + ". Showing the subtitle for " + hold.ToString("0.0") + " s without audio");
        CurrentLineSeconds = hold; PlaybackPreparationSeconds = Time.realtimeSinceStartup - started;
        holdSkipped = false; IsSilentLine = true;
        LineStarted?.Invoke(line);
        SetState(Phase.Speaking);
        float until = Time.realtimeSinceStartup + hold;
        while (version == revision && !holdSkipped && Time.realtimeSinceStartup < until) yield return null;
        if (version == revision) IsSilentLine = false;
    }
    private void MarkTrigger(string kind) { triggerAt = GatekeeperLineTiming.Now; trigger = kind; }
    // The stages tile [trigger, first audio]: pause, line choice, then the voice wait (queue, synthesis,
    // Rhubarb, hand-off; only the part after the line was chosen), clip creation and playback start.
    private GatekeeperLineTiming RecordTiming(GatekeeperScenario.Line line, GatekeeperLiveSpeech.Generated voice, long voiceAt, long clipAt, long firstAt, VoiceFallback fallback)
    {
        float onsetMs = fallback == VoiceFallback.SubtitleOnly ? 0
            : (voice?.stream != null ? voice.stream.FirstAudibleSeconds : GatekeeperLineTiming.FirstSoundOffset(character.CurrentClip))
            * 1000 / Mathf.Max(.01f, Mathf.Abs(character.speech.pitch));
        var timing = new GatekeeperLineTiming
        {
            id = line.id, text = line.text, trigger = trigger, fallback = fallback.ToString(),
            // Compared with the clip's own text: with Kitten, voice is one clause of the line.
            speech = voice != null && voice.speechText != null && voice.speechText != voice.text ? voice.speechText : line.text,
            words = GatekeeperLineTiming.CountWords(line.text), characters = line.text.Length,
            audioSeconds = fallback == VoiceFallback.SubtitleOnly || character.CurrentClip == null ? 0 : voice?.stream != null ? voice.stream.DurationSeconds : character.CurrentClip.length,
            pacingMs = GatekeeperLineTiming.Ms(triggerAt, lineRequestedAt), lineSourceMs = GatekeeperLineTiming.Ms(lineRequestedAt, lineReadyAt),
            totalMs = GatekeeperLineTiming.Ms(triggerAt, firstAt), reaction = reactionId,
            firstSoundMs = GatekeeperLineTiming.Ms(triggerAt, reactionFirstAt != 0 ? reactionFirstAt : firstAt)
                + (reactionFirstAt != 0 ? 0 : onsetMs),
            firstWordMs = fallback == VoiceFallback.SubtitleOnly ? -1 : GatekeeperLineTiming.Ms(triggerAt, firstAt)
                + onsetMs,
            triggerTimestamp = triggerAt
        };
        if (!CurrentWasLive) timing.voice = "prepared clip";
        else if (voice == null) { timing.voice = "live, no voice"; timing.queueMs = GatekeeperLineTiming.Ms(lineReadyAt, voiceAt); }
        else
        {
            timing.voice = voice.requestedAt < lineRequestedAt ? "live, prefetched" : "live, on demand";
            long from = lineReadyAt;
            timing.queueMs = GatekeeperLineTiming.Overlap(Math.Min(voice.requestedAt, from), voice.synthesisStartedAt, from, firstAt);
            timing.synthesisMs = GatekeeperLineTiming.Overlap(voice.synthesisStartedAt, voice.synthesisEndedAt, from, firstAt);
            timing.rhubarbMs = 0; // Rhubarb runs in parallel; no audio waits for it.
            timing.handoffMs = GatekeeperLineTiming.Overlap(voice.synthesisEndedAt, voiceAt, from, firstAt);
            timing.rawSynthesisMs = GatekeeperLineTiming.Ms(voice.synthesisStartedAt, voice.synthesisEndedAt);
            timing.rawRhubarbMs = GatekeeperLineTiming.Ms(voice.analysisStartedAt, voice.analysisEndedAt);
        }
        if (voiceAt != 0 && clipAt != 0) timing.clipMs = GatekeeperLineTiming.Ms(voiceAt, clipAt);
        timing.playbackStartMs = GatekeeperLineTiming.Ms(clipAt != 0 ? clipAt : voiceAt != 0 ? voiceAt : lineReadyAt, firstAt);
        LastTiming = timing;
        if (voice != null && voice.cuesMaterialized && voice.analysis != null && voice.analysis.Status == TaskStatus.RanToCompletion)
            UpdateAnalysisTiming(timing, voice);
        else TimingRecorded?.Invoke(timing);
        return timing;
    }
    private void ReportVoiceFailure(GatekeeperScenario.Line line, string message)
    {
        if (debugLine != null) debugLine.voiceError = message;
        VoiceFailureCount++;
        LastVoiceFailure = "Line '" + line.id + "': " + message + ".";
        Debug.LogWarning("[Gatekeeper voice] " + LastVoiceFailure, this);
    }
    private static string Clause(string message) => string.IsNullOrWhiteSpace(message) ? "unknown error" : message.Trim().TrimEnd('.');
    private void Cancel(bool interruptSpeech = true)
    {
        queuedReply = null;
        revision++; IsSilentLine = false; IsPreparedReaction = false;
        requestCancellation.Cancel(); requestCancellation.Dispose(); requestCancellation = new CancellationTokenSource();
        if (liveSpeech != null && interruptSpeech) liveSpeech.InterruptPending();
        if (performance != null) { StopCoroutine(performance); performance = null; }
        if (character != null) character.StopSpeech();
    }
    private void SetState(Phase phase)
    {
        State = phase; phaseStartedAt = Time.realtimeSinceStartup; if (phase == Phase.Speaking) SpeechStartedFrame = Time.frameCount;
        // Handing the turn back starts a waiting period, except after a scheduled reminder: that one carries on, so the
        // next reminder is timed from the original hand-back. A repeating taunt restarts the clock as before.
        if (IsWaiting && performingReminder < 0) NotifyActivity();
        Changed?.Invoke();
    }
    // Stops at a Try again state. Only for errors that leave no line to show; voice failures never get here.
    private void Halt(string error)
    {
        EndOpening(); EntryRequested = false; requestCancellation.Cancel();
        if (character != null) character.StopSpeech();
        if (liveSpeech != null) liveSpeech.ResetSession();
        prefetch.Clear(); CurrentText = "Something went wrong at the gate. Try again."; RevealWhole(); ClearIdleHolds(); EndReminders();
        SetState(Phase.VoiceFailed); Debug.LogError("[Gatekeeper] " + error, this);
    }
    private void OnDisable()
    {
        Cancel(); EndOpening(); ClearIdleHolds(); if (Encounter != null) Encounter.PatienceChanged -= ForwardPatience; State = Phase.Inactive;
    }
}
