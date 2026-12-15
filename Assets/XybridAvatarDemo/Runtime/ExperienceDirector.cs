using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The experience around Trola's encounter: the title and the road approach (docs/approach.md), entering the camp
// (docs/entry.md), the provoked defeat (docs/defeat.md) and the outcome lettering. It decides when the encounter
// starts, walks the player in once it ends Entered, has Trola strike and knocks the viewpoint down once it ends
// Expelled, letters ACCESS GRANTED / ACCESS DENIED / THROWN OUT, and hands TrolaAtmosphere the camera poses it blends;
// dialogue, patience and endings stay with GatekeeperController and its line sources, and Vesper's line with
// SpiritDirector. Installs on its own, like SpiritDirector, in a scene with TrolaAtmosphere; never with
// -xybridSelfTest, -xybridSpeechTest, or a self-test or speech validation in the scene. -xybridNoOpening, or a
// controller that does not auto-start an authored encounter, keeps the original immediate start (no title, no
// approach); the walk into the camp still runs. -xybridNoTitle starts on the road, as before the title.
public sealed class ExperienceDirector : MonoBehaviour
{
    public const string NoOpeningFlag = "-xybridNoOpening", NoTitleFlag = "-xybridNoTitle";
    private const float MaxStep = 1 / 15f; // A hitch slows the walk rather than jumping it (and its cues) ahead.
    private const float Breath = .35f;     // Trola waits this long after Vesper's warning ends before challenging.
    private const int StepRate = 32000, StepVariants = 4;
    private static readonly Color Parchment = new Color(.93f, .89f, .8f), Faded = new Color(.8f, .76f, .68f);

    public static ExperienceDirector Instance { get; private set; }

    public RoadApproach.Settings timing = new RoadApproach.Settings();
    [Tooltip("The route in metres from the close-up home, along the road: how far back, how much higher and how far to the side the walk starts, and where it halts.")]
    public float startBack = 12.25f, startRise = .21f, startSide = -.3f, arrivalBack = .95f, arrivalRise = .13f;
    [Tooltip("How far above Trola's eyes the walk first looks (towards the camp), easing down to his face.")]
    public float startLookRise = .04f;
    [Tooltip("Vertical field of view during the walk; 0 keeps the close-up's 60 mm lens, which the set is framed for.")]
    public float walkFieldOfView;
    [Tooltip("Fade from black when an approach starts, and the dip that hides a skip's cut, in seconds.")]
    public float fadeInSeconds = 1, skipFadeSeconds = .35f;
    [Range(0, 1)] public float footstepVolume = .32f;

    [Header("Title (docs/approach.md)")]
    public TitleShot.Settings titleTiming = new TitleShot.Settings();
    [Tooltip("Where the title's camera stands, in metres from the close-up home along the road: how far back (about twice the walk's start), how much higher and how far to the side.")]
    public float titleBack = 24, titleRise = 2.6f, titleSide = -.3f;
    [Tooltip("What the title looks at: this far past the middle of the gate (towards the camp) and this high above the ground, in metres; just above the doors, with the towers and the camp's glow in frame.")]
    public float titleLookBeyond = 1, titleLookHeight = 2.2f;
    [Tooltip("Vertical field of view of the title; 0 keeps the close-up's lens (the walk's), so the move down the road does not zoom.")]
    public float titleFieldOfView;
    [Tooltip("The scene's fog density on the title, as a share of its own, so the far camp reads; eased back over the move. 1 leaves the fog alone.")]
    [Range(.1f, 1)] public float titleFog = .6f;
    public string titleText = "NIGHT WATCH", titleStartLabel = "Start";
    public int titleFontSize = 116;
    [Tooltip("Heights of the title lettering and the Start button, as a share of the screen from the bottom: the lettering sits in the sky above the watchtowers, Start over the road.")]
    [Range(0, 1)] public float titleHeight = .77f, titleStartHeight = .2f;

    [Header("Outcome lettering (docs/entry.md, docs/defeat.md)")]
    public OutcomeLettering.Settings letteringTiming = new OutcomeLettering.Settings();
    [Tooltip("Size of the lettering, and the height (share of the screen) of ACCESS GRANTED: above Trola's subtitle and the choices.")]
    public int letteringFontSize = 92;
    [Range(0, 1)] public float grantedHeight = .72f;
    public Color grantedColor = new Color(.624f, .847f, .949f), deniedColor = new Color(.69f, .078f, .118f);
    public string grantedTitle = "ACCESS GRANTED", deniedTitle = "ACCESS DENIED";
    [Tooltip("ACCESS DENIED's explanation when the encounter supplies none.")]
    [TextArea] public string cardRefused = "Trola wasn't convinced.";
    [Tooltip("A beat after his refusal before ACCESS DENIED fades in, in seconds, and the darkness of the soft band behind it.")]
    public float deniedDelay = .3f;
    [Range(0, 1)] public float deniedDim = .6f;

    [Header("Entering the camp (docs/entry.md)")]
    public CampEntry.Settings entryTiming = new CampEntry.Settings();
    [Tooltip("Which side of Trola the walk passes: 1 his right (screen left in the close-up), -1 his left; and the gap left between his body and the path, in metres.")]
    public float passSide = 1, passClearance = .8f;
    [Tooltip("Eye height of the walk above Trola's feet, and how far before and after the gate's centre the path runs straight through it, in metres.")]
    public float entryEyeHeight = 1.45f, beforeGate = 1.6f, throughGate = 1f;
    [Tooltip("Where the gaze settles: this far past the gate, at this height.")]
    public float campLookDistance = 7, campLookHeight = 1.3f;
    [Tooltip("Vertical field of view of the walk in; 0 keeps the close-up's lens.")]
    public float entryFieldOfView;
    [Tooltip("A beat after his send-off before the walk starts, and the dialogue's fade as it starts, in seconds.")]
    public float entryDelay = .2f, interfaceFadeSeconds = .4f;
    [TextArea] public string cardTitle = "Inside the camp";
    [TextArea] public string cardPassed = "You paid Trola's toll and walked through his gate.";
    [TextArea] public string cardLiked = "Trola laughed you through his gate. His fire is waiting.";

    [Header("Provoked defeat (docs/defeat.md)")]
    public Knockdown.Settings defeatTiming = new Knockdown.Settings();
    [Tooltip("A beat after his last line before he strikes, in seconds.")]
    public float strikeDelay = .25f;
    [Tooltip("The picture dips this far to black as the blow lands, recovering over impactRecover seconds to a dazed level.")]
    [Range(0, 1)] public float impactDip = .55f, dazed = .18f;
    public float impactRecover = .7f;
    [Range(0, 1)] public float impactVolume = 1;
    [TextArea] public string cardDefeatTitle = "THROWN OUT";
    [TextArea] public string cardDefeat = "You pushed Trola too far.";

    public GatekeeperController Controller { get; private set; }
    public RoadApproach Approach { get; private set; }
    public bool IsApproaching => Approach != null;
    // Plays the road approach at the start and on Try again; false with -xybridNoOpening (the walk in still runs).
    public bool Opens { get; private set; }
    // The title opens the Play session's first encounter; false with -xybridNoOpening or -xybridNoTitle.
    public bool ShowsTitle { get; private set; }
    // The title, from its fade from black until the camera lands on the road (Showing, then Leaving); null otherwise.
    public TitleShot Title { get; private set; }
    public bool IsTitle => Title != null;
    // Start (the button, Enter, Return or keypad Enter, or StartFromTitle) is taken.
    public bool CanStart => Title != null && Title.Current == TitleShot.Stage.Showing;
    public Button TitleStartButton => startButton;
    public Text TitleText => titleLabel;
    public bool TitleShown => titleRoot != null && titleRoot.activeSelf;
    public float TitleAlpha => Title != null ? Title.InterfaceAlpha : 0;
    // CampSoundscape's title mix: 1 on the title, eased to 0 as the camera reaches the road.
    public float TitleMix => Title != null ? Title.Weight : 0;
    public CampEntry Entry { get; private set; }
    public bool IsEntering => Entry != null;
    public Knockdown Defeat { get; private set; }
    public bool IsDefeated => Defeat != null;
    // The encounter ended Entered (the walk in), Expelled (the strike and the fall) or calmly Refused (ACCESS DENIED at
    // the gate), and this director plays it out and shows the end card with its own Try again (GatekeeperView then
    // hides its own Try again and caption). Everything once the director has failed is the view's again, as are
    // Departed and a voice failure.
    public bool OwnsEnding => !broken && Controller != null && Controller.State == GatekeeperController.Phase.Ended
        && (Controller.Ending == GatekeeperEnding.Entered || Controller.Ending == GatekeeperEnding.Expelled || Controller.Ending == GatekeeperEnding.Refused);
    public bool CardShown => card != null && card.activeSelf;
    public Button TryAgainButton => cardButton;
    // The outcome's lettering: what shows (Granted on the banner, Denied and ThrownOut as the card's heading), its text,
    // its opacity and its Text; LastOutcome is the last shown this encounter (admission's passes once faded).
    public OutcomeLettering Lettering { get; private set; }
    public OutcomeLettering.Kind OutcomeShowing => Lettering != null ? Lettering.Current : OutcomeLettering.Kind.None;
    public OutcomeLettering.Kind LastOutcome { get; private set; }
    public string OutcomeHeading => Heading(OutcomeShowing);
    public float OutcomeAlpha => Lettering != null ? Lettering.Alpha : 0;
    public Text OutcomeText => OutcomeShowing == OutcomeLettering.Kind.Granted ? bannerText : OutcomeShowing != OutcomeLettering.Kind.None ? cardHeading : null;
    public bool OutcomeDimmed => cardDim != null && cardDim.enabled && CardShown;
    // Space or Skip opening, until Trola's challenge starts; the settle that follows is never cut while he speaks. Never
    // on the title: the approach is not running yet.
    public bool CanSkip => Approach != null && !Approach.Raised(RoadApproach.Cue.Challenge);
    public int Approaches { get; private set; }
    public float FadeAlpha => fadeAlpha;
    public Button SkipButton => skipButton;
    // One line for F4 and the session dump.
    public static string Describe()
    {
        var director = Instance;
        if (director == null) return "Opening: off (immediate start)";
        if (director.broken) return "Opening: off for this session after an error";
        string lettering = director.OutcomeShowing == OutcomeLettering.Kind.None ? ""
            : "; lettering " + director.OutcomeHeading + " " + director.OutcomeAlpha.ToString("0.00");
        return director.Stage() + lettering;
    }
    private string Stage()
    {
        if (Defeat != null) return "Knocked down: " + Defeat.Current + " " + Defeat.StageSeconds.ToString("0.0") + " s";
        if (Entry != null)
            return "Entering the camp: " + Entry.Current + " " + Entry.StageSeconds.ToString("0.0") + " s; " + Entry.Length.ToString("0.0") + " m at "
                + Entry.CruiseSpeed.ToString("0.0") + " m/s";
        if (!Opens) return "Opening: off (-xybridNoOpening or no authored auto-start); entering the camp on";
        var spirit = SpiritDirector.Instance;
        string voices = "Trola's voice " + (Controller.OpeningVoiceSettled ? "ready" : "preparing") + ", Vesper's "
            + (spirit == null ? "absent" : spirit.ApproachReady ? "ready" : "preparing");
        if (Title != null)
            return "Title: " + Title.Current + " " + (Title.Current == TitleShot.Stage.Showing ? Title.Clock : Title.StageSeconds).ToString("0.0") + " s; "
                + voices + (CanStart ? "; Start or Enter begins" : "");
        if (Approach == null) return "Opening: done (" + Approaches + " this session; Try again replays the road)";
        return "Opening: " + Approach.Current + " " + Approach.StageSeconds.ToString("0.0") + " s; " + voices + (Approach.Skipped ? "; skipped" : "");
    }

    private TrolaAtmosphere atmosphere;
    private GatekeeperView view;
    private GatekeeperBarrier barrier;
    private Canvas fadeCanvas;
    private Image fade;
    private float fadeAlpha, fadeTarget, fadeSeconds = 1;
    private CanvasGroup dialogue; // On the view's canvas: hidden on the title, fading out as the walk in starts.
    private float dialogueAlpha = 1, dialogueTarget = 1;
    private RoadApproach pending; // Built with the encounter, so Trola's watch and the camera share it; walked once launched.
    private GameObject titleRoot;
    private CanvasGroup titleGroup;
    private Text titleLabel;
    private Button startButton;
    private float sceneFog = -1; // The scene's own fog density while the title thins it; -1 when untouched.
    private GameObject card, banner;
    private CanvasGroup cardGroup, bannerGroup;
    private Text cardHeading, cardLine, bannerText;
    private Shadow[] headingShadows;
    private RawImage cardDim;
    private RectTransform bannerArt, cardBanner; // The interface skin's band and bars behind the lettering (docs/interface.md); null without it.
    private Image reasonBar;
    private Texture2D dimTexture;
    private Button cardButton;
    private bool endingRan, reactionCued, admitted, preparing;
    private float endingWait;
    private GatekeeperPerformer performer;
    private AudioClip thud;
    private Button skipButton;
    private AudioSource steps;
    private AudioClip[] stepClips;
    private int stepIndex;
    private bool begun, broken;
    private float quietFor;
    private static bool titleSeen;
    private readonly XorShift32 dice = new XorShift32((uint)Environment.TickCount);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPlaySession() { Instance = null; titleSeen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (HasArgument("-xybridSelfTest") || HasArgument("-xybridSpeechTest")) return;
        var controller = FindAnyObjectByType<GatekeeperController>();
        var atmosphere = FindAnyObjectByType<TrolaAtmosphere>();
        if (controller == null || controller.scenario == null) return;
        if (atmosphere == null || atmosphere.portraitCamera == null || atmosphere.actor == null || UnderTest()) return;
        // After every Awake, before the controller's Start: the encounter now begins at the gate, not 0.5 s into Play.
        bool opens = !HasArgument(NoOpeningFlag) && controller.autoStart && controller.scenario.authoredConversation;
        if (opens) controller.autoStart = false;
        var director = new GameObject("Experience director (runtime)").AddComponent<ExperienceDirector>();
        director.Controller = controller; director.atmosphere = atmosphere; director.Opens = opens;
        director.ShowsTitle = opens && !HasArgument(NoTitleFlag);
    }
    private static bool HasArgument(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;
    private static bool UnderTest() => FindAnyObjectByType<GatekeeperSelfTest>() != null || FindAnyObjectByType<GatekeeperSpeechValidation>() != null;

    private void Awake() { Instance = this; Lettering = new OutcomeLettering(letteringTiming); }

    private void Start()
    {
        view = FindAnyObjectByType<GatekeeperView>();
        barrier = FindAnyObjectByType<GatekeeperBarrier>();
        if (Controller != null) Controller.Restarted += OnRestarted;
        try
        {
            BuildFade(); BuildFootsteps();
            // The title opens the Play session once; every later encounter (Try again) starts on the road.
            if (Opens && !(ShowsTitle && !titleSeen ? BeginTitle() : BeginApproach())) throw new InvalidOperationException("the encounter could not be prepared");
        }
        catch (Exception error) { Fallback(error); }
    }

    // A new encounter waits at the gate (PrepareOpening raises Restarted: input, Vesper, choices and timers reset) with
    // its challenge voicing; Trola goes to the fire to watch the road, Vesper's warning is prefetched and the doors shut.
    // The approach is built now (pending), so his watch and the camera share it from the first frame.
    private bool PrepareEncounter()
    {
        preparing = true;
        try { if (!Controller.PrepareOpening()) return false; }
        finally { preparing = false; }
        begun = true;
        pending = new RoadApproach(timing, BuildRoute());
        performer = Controller.GetComponent<GatekeeperPerformer>();
        if (performer != null) performer.BeginWatch(pending);
        SpiritDirector.Instance?.PrepareApproach();
        if (barrier != null) barrier.Settle();
        return true;
    }

    // Plays (or replays) the approach from the road: a new encounter is prepared and waits at the gate. False when it
    // cannot run (no opening, suspended, broken, or the scene is invalid); Try again then restarts the encounter directly.
    public bool BeginApproach()
    {
        if (!Opens || broken || Controller == null || Controller.IsSuspended) return false;
        EndApproach(); EndTitle();
        if (!PrepareEncounter()) return false;
        Approach = pending; pending = null;
        Approaches++; quietFor = 0;
        Deselect();
        FadeFromBlack(fadeInSeconds);
        ApplyPose();
        return true;
    }
    public bool Replay() => BeginApproach();

    // ---------------------------------------------------------------- Title (docs/approach.md)
    // The Play session's first encounter opens on the title: a distant, drifting view of the camp at night under
    // NIGHT WATCH and Start, faded in from black. The encounter is prepared as it appears, so Trola's challenge and
    // Vesper's warning are voiced while the player looks; Start eases the camera down the road into the walk.
    private bool BeginTitle()
    {
        if (!Opens || broken || Controller == null || Controller.IsSuspended) return false;
        EndApproach(); EndTitle();
        if (!PrepareEncounter()) return false;
        titleSeen = true;
        pending.MinimumHold = 0; // The title has held the distant view: with speech ready, the walk starts as the camera lands.
        Title = new TitleShot(titleTiming, BuildTitleRoute());
        if (titleRoot == null) BuildTitle();
        titleGroup.alpha = 0; titleGroup.interactable = titleGroup.blocksRaycasts = false;
        titleRoot.SetActive(true);
        HideDialogue(); // No subtitle, voice status or Skip on the title.
        Deselect();
        FadeFromBlack(titleTiming.fadeInSeconds);
        ApplyTitlePose();
        return true;
    }

    // Start (the button, Enter, Return or keypad Enter): the lettering fades while the camera eases down the road to the
    // walk's first pose, which the approach then takes on without a cut or a fade. Once; false without a waiting title,
    // so a Submit on the selected button and the Enter key in the same frame start it only once.
    public bool StartFromTitle()
    {
        // Not before the lettering is up (the button's own gate): an early Enter must not skip a title never seen.
        if (!CanStart || pending == null || Title.InterfaceAlpha <= .2f) return false;
        try
        {
            var route = pending.Path;
            // The walk's first focus: on Trola where he stands now (at the fire), as TrolaAtmosphere focuses on the road.
            Vector3 aim = route.lookFrom - route.start, face = atmosphere.actor.position + atmosphere.lookOffset;
            float focus = aim.sqrMagnitude > 1e-6f ? Vector3.Dot(face - route.start, aim.normalized) : Vector3.Distance(face, route.start);
            Title.Leave(route.start, route.lookFrom, route.fieldOfView, focus);
            titleGroup.interactable = titleGroup.blocksRaycasts = false;
            Deselect();
            return true;
        }
        catch (Exception error) { Fallback(error); return false; }
    }

    private void TickTitle()
    {
        // Someone else started or stopped the encounter (a debug restart, jump or suspension): stand down at the close-up.
        if (!Controller.IsOpening) { EndTitle(); return; }
        var keyboard = Keyboard.current;
        if (CanStart && keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) StartFromTitle();
        if (Title == null) return;
        if (Title.Advance(Mathf.Min(Time.unscaledDeltaTime, MaxStep))) { LaunchApproach(); return; }
        ApplyTitlePose();
    }

    private void ApplyTitlePose()
    {
        var pose = Title.Evaluate();
        atmosphere.SetCinematicPose(pose.position, pose.rotation, pose.fieldOfView, 1, pose.focusDistance);
        ThinFog(Title.Weight);
    }

    // The camera has landed exactly on the walk's first pose: the approach takes it from here, with no fade, and the
    // dialogue canvas (the Skip button) comes back.
    private void LaunchApproach()
    {
        var road = pending;
        EndTitle(false);
        Approach = road; pending = null;
        Approaches++; quietFor = 0;
        dialogueTarget = 1;
        Deselect();
        ApplyPose();
    }

    // Drops the title's lettering and its fog. standDown: the encounter left the opening without it (a debug restart,
    // jump, suspension, a new approach or an error): the camera goes home, Trola leaves the fire, Vesper stops and the
    // dialogue returns, as when an approach stands down.
    private void EndTitle(bool standDown = true)
    {
        if (Title == null) return;
        Title = null;
        if (titleRoot != null) titleRoot.SetActive(false);
        RestoreFog();
        if (!standDown) return;
        pending = null;
        if (performer != null) performer.EndWatch();
        if (atmosphere != null) atmosphere.ClearCinematicPose();
        SpiritDirector.Instance?.EndApproach(true);
        RestoreDialogue();
    }

    // The lettering and Start fade in after the fade from black and out as the move starts.
    private void AnimateTitle()
    {
        if (titleRoot == null) return;
        bool show = Title != null && (CanStart || Title.InterfaceAlpha > 0);
        if (titleRoot.activeSelf != show) titleRoot.SetActive(show);
        if (!show) return;
        float alpha = Title.InterfaceAlpha;
        titleGroup.alpha = alpha;
        titleGroup.interactable = titleGroup.blocksRaycasts = CanStart && alpha > .2f;
    }

    // From the close-up home, back along the road and up; looking just above the middle of the gate (between its hinges),
    // a little towards the camp, so both towers, the road and the camp's fires sit in frame.
    private TitleShot.Route BuildTitleRoute()
    {
        Vector3 home = atmosphere.HomePosition, feet = atmosphere.actor.position, face = feet + atmosphere.lookOffset;
        Vector3 back = home - face; back.y = 0; // Along the road, away from the gate.
        back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, back);
        Vector3 gate = feet - back * 6; // Fallback: on past Trola, away from the road.
        if (barrier != null && barrier.hinge != null)
            gate = barrier.secondHinge != null ? (barrier.hinge.position + barrier.secondHinge.position) / 2 : barrier.hinge.position;
        Vector3 look = gate - back * titleLookBeyond; look.y = feet.y + titleLookHeight;
        return new TitleShot.Route
        {
            position = home + back * titleBack + Vector3.up * titleRise + side * titleSide, lookAt = look, back = back, side = side,
            fieldOfView = titleFieldOfView > 0 ? titleFieldOfView : atmosphere.HomeFieldOfView
        };
    }

    // The far view thins the scene's fog (titleFog), easing back to the scene's own with the title's weight.
    private void ThinFog(float weight)
    {
        if (titleFog >= 1 && sceneFog < 0) return;
        if (sceneFog < 0) sceneFog = RenderSettings.fogDensity;
        RenderSettings.fogDensity = sceneFog * Mathf.Lerp(1, Mathf.Clamp(titleFog, .1f, 1), Mathf.Clamp01(weight));
    }
    private void RestoreFog()
    {
        if (sceneFog < 0) return;
        RenderSettings.fogDensity = sceneFog; sceneFog = -1;
    }

    private void BuildTitle()
    {
        titleRoot = Overlay("Title");
        titleGroup = titleRoot.AddComponent<CanvasGroup>();
        titleLabel = MakeText(titleRoot.transform, "Night watch", titleFontSize, Parchment, titleHeight);
        titleLabel.text = titleText;
        SoftShadow(titleLabel.gameObject);
        startButton = MakeButton(titleRoot.transform, "Start", titleStartLabel, () => StartFromTitle(), titleStartHeight, new Vector2(260, 58), 30);
        titleRoot.SetActive(false);
    }

    // ---------------------------------------------------------------- The road approach
    // Space / Skip opening: cancels the walk's cues and cuts, through a short dip to black, to the close-up as Trola
    // challenges. Only before the challenge (CanSkip).
    public void Skip()
    {
        if (!CanSkip) return;
        try
        {
            StopSteps();
            Handle(Approach.Skip());
            FadeFromBlack(skipFadeSeconds);
            EndApproach();
        }
        catch (Exception error) { Fallback(error); }
    }

    private void Update()
    {
        if (Title != null)
        {
            try { TickTitle(); }
            catch (Exception error) { Fallback(error); }
        }
        if (Approach != null)
        {
            try { Tick(); }
            catch (Exception error) { Fallback(error); }
        }
        try
        {
            if (!broken) WatchAdmission();
            // His last line has been said: after a beat, walk in (Entered), strike (Expelled) or letter ACCESS DENIED at
            // the gate (a calm refusal).
            if (Entry == null && Defeat == null && !endingRan && OwnsEnding)
            {
                endingWait += Time.unscaledDeltaTime;
                var ending = Controller.Ending;
                float delay = ending == GatekeeperEnding.Expelled ? strikeDelay : ending == GatekeeperEnding.Refused ? deniedDelay : entryDelay;
                if (endingWait >= delay)
                {
                    if (ending == GatekeeperEnding.Expelled) BeginDefeat();
                    else if (ending == GatekeeperEnding.Entered) BeginEntry();
                    else ShowDenied();
                }
            }
            if (Entry != null) TickEntry();
            if (Defeat != null) TickDefeat(Mathf.Min(Time.unscaledDeltaTime, MaxStep), false);
        }
        catch (Exception error) { Fallback(error); }
        RefreshSkip();
        AnimateFade();
        AnimateDialogue();
        AnimateTitle();
        AnimateLettering();
        AnimateCard();
        RefreshCanvas();
    }

    private void Tick()
    {
        // Someone else started or stopped the encounter (a debug restart, jump or suspension): stand down at the close-up.
        if (!Approach.Raised(RoadApproach.Cue.Challenge) && !Controller.IsOpening) { EndApproach(); return; }
        var keyboard = Keyboard.current;
        if (CanSkip && keyboard != null && keyboard.spaceKey.wasPressedThisFrame && !Typing()) { Skip(); return; }
        var spirit = SpiritDirector.Instance;
        bool ready = Controller.OpeningVoiceSettled && (spirit == null || spirit.ApproachReady);
        float step = Mathf.Min(Time.unscaledDeltaTime, MaxStep);
        quietFor = spirit != null && spirit.IsWarning ? 0 : quietFor + step; // She finishes her warning before he speaks.
        Handle(Approach.Advance(step, ready, quietFor >= Breath));
        if (Approach == null) return;
        ApplyPose();
        if (Approach.Current == RoadApproach.Stage.Done) EndApproach();
    }

    private void Handle(RoadApproach.Cue cues)
    {
        var spirit = SpiritDirector.Instance;
        if ((cues & RoadApproach.Cue.Footstep) != 0) Step(Approach.Pace);
        if ((cues & RoadApproach.Cue.Warning) != 0) spirit?.SayApproach();
        if ((cues & RoadApproach.Cue.Challenge) != 0)
        {
            if (performer != null) performer.EndWatch();
            spirit?.EndApproach(Approach.Skipped); // She is never heard over him.
            Deselect(); // A button still selected from a click (Try again, Skip) must not take a Submit while he speaks.
            Controller.StartOpening();
        }
        if ((cues & RoadApproach.Cue.Settled) != 0) Controller.FinishOpening(); // Answers go live in the close-up.
    }

    private void ApplyPose()
    {
        var pose = Approach.Evaluate();
        atmosphere.SetCinematicPose(pose.position, pose.rotation, pose.fieldOfView, Approach.CinematicWeight);
    }

    private void EndApproach()
    {
        if (Approach == null) return;
        Approach = null;
        if (performer != null) performer.EndWatch();
        if (atmosphere != null) atmosphere.ClearCinematicPose();
        StopSteps();
        SpiritDirector.Instance?.EndApproach(true);
        if (Controller != null) Controller.FinishOpening(); // No-op unless the challenge started and the settle was cut short.
    }

    // ---------------------------------------------------------------- Outcome lettering (docs/entry.md, docs/defeat.md)
    // ACCESS GRANTED the frame admission swings the doors open (GateOpenRequested with a Passed or Liked outcome), once
    // per encounter: non-interactive and above the subtitle and the choices, gone after its fade in, hold and fade out.
    private void WatchAdmission()
    {
        if (admitted || Controller == null || Controller.IsOpening || !Controller.GateOpenRequested) return;
        var outcome = Controller.Outcome;
        if (outcome != GatekeeperOutcome.Passed && outcome != GatekeeperOutcome.Liked) return;
        admitted = true;
        if (banner == null) BuildBanner();
        bannerText.text = grantedTitle; bannerText.color = grantedColor; bannerText.fontSize = letteringFontSize;
        Place(bannerText.rectTransform, grantedHeight, letteringFontSize, .05f);
        GatekeeperSkin.PlaceBanner(bannerArt, grantedHeight);
        Letter(OutcomeLettering.Kind.Granted);
        bannerGroup.alpha = 0;
        banner.SetActive(true);
    }

    // A calm refusal, once he has finished: ACCESS DENIED over a soft dim band, the reason (Prompt.EndDetail) and Try
    // again, at the gate. No strike and no black: the scene, his last subtitle and Vesper's words stay.
    private void ShowDenied()
    {
        endingRan = true;
        Deselect();
        ShowCard(deniedTitle, cardRefused, OutcomeLettering.Kind.Denied);
    }

    private void Letter(OutcomeLettering.Kind kind)
    {
        Lettering = new OutcomeLettering(letteringTiming); // Picks up Inspector changes.
        Lettering.Show(kind); LastOutcome = kind;
    }
    // Admission passes when an ending starts (the walk in, or the strike after a gate closed again).
    private void EndAdmission()
    {
        if (Lettering != null && Lettering.Current == OutcomeLettering.Kind.Granted) Lettering.Clear();
    }
    private string Heading(OutcomeLettering.Kind kind) => kind == OutcomeLettering.Kind.Granted ? grantedTitle
        : kind == OutcomeLettering.Kind.Denied ? deniedTitle : kind == OutcomeLettering.Kind.ThrownOut ? cardDefeatTitle : "";

    private void AnimateLettering()
    {
        if (Lettering == null) return;
        Lettering.Advance(Time.unscaledDeltaTime);
        if (banner == null) return;
        bool show = Lettering.Current == OutcomeLettering.Kind.Granted;
        if (banner.activeSelf != show) banner.SetActive(show);
        if (show) bannerGroup.alpha = Lettering.Alpha;
    }

    // Everything an outcome put up goes (Restarted, Try again, a debug restart or an error): the lettering, its timers,
    // the banner, the dim and the card.
    private void ClearOutcome()
    {
        if (Lettering != null) Lettering.Clear();
        LastOutcome = OutcomeLettering.Kind.None;
        if (banner != null) { bannerGroup.alpha = 0; banner.SetActive(false); }
        HideCard();
    }

    private void BuildBanner()
    {
        banner = Overlay("Outcome lettering");
        bannerGroup = banner.AddComponent<CanvasGroup>();
        bannerGroup.interactable = bannerGroup.blocksRaycasts = false; // Never in the way of the choices under it.
        bannerArt = GatekeeperSkin.Current?.Banner(banner.transform); // First: behind the lettering.
        bannerText = MakeText(banner.transform, "Lettering", letteringFontSize, grantedColor, grantedHeight);
        SoftShadow(bannerText.gameObject);
        banner.SetActive(false);
    }

    // ---------------------------------------------------------------- Entering the camp (docs/entry.md)
    // From the close-up as it stands (no cut): around Trola on his passSide, straight through the open gate, the dialogue
    // fading as the walk starts and the picture going black as the gate is crossed; then the end card.
    private void BeginEntry()
    {
        endingRan = true;
        EndAdmission();
        SpiritDirector.Instance?.InterruptAdvice();
        Deselect(); // The Enter camp button must not take a Submit meanwhile.
        Entry = new CampEntry(entryTiming, BuildEntryRoute());
        dialogueTarget = 0;
        ApplyEntryPose();
    }

    private void TickEntry()
    {
        var cues = Entry.Advance(Mathf.Min(Time.unscaledDeltaTime, MaxStep));
        if ((cues & CampEntry.Cue.Footstep) != 0) Step(Entry.Pace);
        if ((cues & CampEntry.Cue.FadeOut) != 0) FadeToBlack(Entry.FadeSeconds);
        if ((cues & CampEntry.Cue.Card) != 0)
            ShowCard(cardTitle, Controller != null && Controller.Outcome == GatekeeperOutcome.Liked ? cardLiked : cardPassed);
        ApplyEntryPose(); // Renewed under the card too: the camera stays inside until Try again.
    }

    private void ApplyEntryPose()
    {
        var pose = Entry.Evaluate();
        atmosphere.SetCinematicPose(pose.position, pose.rotation, pose.fieldOfView, 1, pose.focusDistance);
    }

    // The end card's Try again: replays the approach from the road (never the title again), or restarts at the gate
    // without one (the doors snap shut under the black, as for an approach).
    public void TryAgain()
    {
        if (!BeginApproach() && Controller != null && Controller.Restart() && barrier != null) barrier.Settle();
    }

    // A new encounter (Try again, a debug restart or jump) drops the walk or the fall, the lettering, the card and the
    // black; someone else's restart while the title shows stands the title down at the close-up.
    private void OnRestarted()
    {
        if (!preparing) EndTitle();
        bool black = fadeTarget >= 1 || Entry != null || Defeat != null;
        EndEntry(); EndDefeat(); ClearOutcome();
        endingRan = false; endingWait = 0;
        admitted = Controller != null && Controller.GateOpenRequested; // A debug jump into talk after admission is no new admission.
        if (black) FadeFromBlack(fadeInSeconds);
    }

    // ---------------------------------------------------------------- Provoked defeat (docs/defeat.md)
    // His last line said, Trola strikes (GatekeeperPerformer); the camera holds the close-up through the wind-up and
    // takes over the frame the blow lands: recoil, fall, black and the card. Vesper reacts once the lettering is readable.
    private void BeginDefeat()
    {
        endingRan = true;
        EndAdmission();
        Deselect();
        if (performer == null) performer = FindAnyObjectByType<GatekeeperPerformer>();
        float fallback = defeatTiming.impactSeconds;
        if (performer != null)
        {
            performer.StrikeImpact -= OnStrikeImpact; performer.StrikeImpact += OnStrikeImpact;
            if (performer.Strike()) fallback = performer.StrikeImpactSeconds + .4f; // Its impact leads; the timer only covers a lost event.
        }
        Defeat = new Knockdown(defeatTiming, fallback);
        SpiritDirector.Instance?.PrepareReaction();
    }
    // The performer finishes in LateUpdate. Start recoil and sound here, before the camera writes
    // this frame, without advancing the clock a second time.
    private void OnStrikeImpact()
    {
        if (Defeat == null || Defeat.HasRoute) return;
        try { TickDefeat(0, true); }
        catch (Exception error) { Fallback(error); }
    }

    private void TickDefeat(float step, bool landed)
    {
        var cues = Defeat.Advance(step, landed, BuildDefeatRoute);
        if ((cues & Knockdown.Cue.Impact) != 0)
        {
            CampSoundscape.Instance?.Strike();
            Thud(impactVolume, .85f);
            Dip(impactDip, dazed, impactRecover);
            dialogueTarget = 0;
        }
        if ((cues & Knockdown.Cue.Landed) != 0) Thud(impactVolume * .5f, 1.3f);
        if ((cues & Knockdown.Cue.FadeOut) != 0) FadeToBlack(defeatTiming.fadeSeconds);
        if ((cues & Knockdown.Cue.Card) != 0) ShowCard(cardDefeatTitle, cardDefeat, OutcomeLettering.Kind.ThrownOut);
        if (!reactionCued && OutcomeShowing == OutcomeLettering.Kind.ThrownOut && OutcomeAlpha >= .95f)
        {
            reactionCued = true;
            SpiritDirector.Instance?.SayReaction(card.transform);
        }
        if (Defeat.HasRoute)
        {
            var pose = Defeat.Evaluate();
            atmosphere.SetCinematicPose(pose.position, pose.rotation, pose.fieldOfView, Defeat.CinematicWeight, pose.focusDistance);
        }
    }

    private void EndDefeat()
    {
        if (Defeat != null && Defeat.HasRoute && atmosphere != null) atmosphere.ClearCinematicPose();
        if (Defeat != null) SpiritDirector.Instance?.EndReaction(true);
        Defeat = null; reactionCued = false;
        if (performer != null) performer.StrikeImpact -= OnStrikeImpact;
        HideCard();
        RestoreDialogue();
    }

    // From the camera as the blow lands, away from his face along the ground.
    private Knockdown.Route BuildDefeatRoute()
    {
        var lens = atmosphere.portraitCamera.transform;
        Vector3 feet = atmosphere.actor.position, face = feet + atmosphere.lookOffset;
        Vector3 back = lens.position - face; back.y = 0;
        back = back.sqrMagnitude > 1e-4f ? back.normalized : -lens.forward;
        return new Knockdown.Route
        {
            start = lens.position, startRotation = lens.rotation, back = back, side = Vector3.Cross(Vector3.up, back).normalized,
            face = face, floor = feet.y, fieldOfView = atmosphere.portraitCamera.fieldOfView
        };
    }

    private void Thud(float volume, float pitch)
    {
        if (steps == null || thud == null || volume <= 0) return;
        steps.pitch = pitch;
        steps.PlayOneShot(thud, Mathf.Clamp01(volume));
    }

    private void EndEntry()
    {
        if (Entry != null && atmosphere != null) atmosphere.ClearCinematicPose();
        Entry = null;
        StopSteps();
        HideCard();
        RestoreDialogue();
    }

    private CampEntry.Route BuildEntryRoute()
    {
        var lens = atmosphere.portraitCamera.transform;
        Vector3 start = lens.position, feet = atmosphere.actor.position, face = feet + atmosphere.lookOffset;
        Vector3 inward = face - start; inward.y = 0; // Fallback: on through Trola, away from the road.
        inward = inward.sqrMagnitude > 1e-4f ? inward.normalized : Vector3.forward;
        Vector3 gate = feet + inward * 6;
        if (barrier != null && barrier.hinge != null && barrier.secondHinge != null)
        {
            gate = (barrier.hinge.position + barrier.secondHinge.position) / 2; // The doors hinge at either side of the opening.
            var through = gate - feet; through.y = 0;
            if (through.sqrMagnitude > 1e-4f) inward = through.normalized;
        }
        gate.y = feet.y;
        Vector3 side = Vector3.Cross(inward, Vector3.up).normalized * (passSide < 0 ? -1 : 1);
        // Trola's half-width towards that side, from his renderers, within reason (a bad bound must not send the walk away).
        var body = ActorBounds(feet);
        float half = Mathf.Clamp(Mathf.Abs(side.x) * body.extents.x + Mathf.Abs(side.z) * body.extents.z, .35f, 1.6f);
        Vector3 centre = new Vector3(body.center.x, feet.y, body.center.z);
        float eye = feet.y + entryEyeHeight;
        Vector3 beside = centre + side * (half + passClearance); beside.y = Mathf.Lerp(start.y, eye, .6f);
        Vector3 before = gate - inward * beforeGate; before.y = eye;
        Vector3 inside = gate + inward * throughGate; inside.y = eye;
        Vector3 settle = gate + inward * campLookDistance; settle.y = feet.y + campLookHeight;
        return new CampEntry.Route
        {
            points = new[] { start, beside, before, inside },
            lookFrom = start + lens.forward * Mathf.Max(.5f, Vector3.Distance(start, face)), lookTo = settle,
            fieldOfView = entryFieldOfView > 0 ? entryFieldOfView : atmosphere.HomeFieldOfView
        };
    }
    public Bounds ActorBounds(Vector3 feet)
    {
        bool any = false; var bounds = new Bounds(feet + Vector3.up, new Vector3(1, 2, 1));
        foreach (var part in atmosphere.actor.GetComponentsInChildren<Renderer>())
        {
            if (!part.enabled || !part.gameObject.activeInHierarchy || part is ParticleSystemRenderer) continue;
            if (!any) { bounds = part.bounds; any = true; } else bounds.Encapsulate(part.bounds);
        }
        return bounds;
    }

    // The dialogue canvas (subtitle, reply field, buttons) is hidden on the title, fades out as the walk in starts and
    // comes back on restart.
    private void AnimateDialogue()
    {
        if (dialogueAlpha == dialogueTarget) return;
        if (!FindDialogue()) return;
        dialogueAlpha = Mathf.MoveTowards(dialogueAlpha, dialogueTarget, Time.unscaledDeltaTime / Mathf.Max(.01f, interfaceFadeSeconds));
        dialogue.alpha = dialogueAlpha; dialogue.interactable = dialogue.blocksRaycasts = dialogueAlpha > .5f;
    }
    private bool FindDialogue()
    {
        if (dialogue == null && view != null && !view.TryGetComponent(out dialogue)) dialogue = view.gameObject.AddComponent<CanvasGroup>();
        return dialogue != null;
    }
    private void HideDialogue()
    {
        dialogueAlpha = dialogueTarget = 0;
        if (FindDialogue()) { dialogue.alpha = 0; dialogue.interactable = dialogue.blocksRaycasts = false; }
    }
    private void RestoreDialogue()
    {
        dialogueAlpha = dialogueTarget = 1;
        if (dialogue != null) { dialogue.alpha = 1; dialogue.interactable = dialogue.blocksRaycasts = true; }
    }

    // The end card, over the black or (a calm refusal) over the scene: the heading, the reason and Try again, all children
    // of the card. Built once on the fade canvas from the view's font and a copy of its Send button (like Skip opening).
    // kind None is the business card after entering the camp ("Inside the camp", warm, half a second's fade); Denied and
    // ThrownOut letter the heading large in crimson with a soft shadow, fading in with the lettering's timing.
    private void ShowCard(string title, string line, OutcomeLettering.Kind kind = OutcomeLettering.Kind.None)
    {
        if (card == null) BuildCard();
        bool lettered = kind != OutcomeLettering.Kind.None;
        cardHeading.text = title;
        cardHeading.fontSize = lettered ? letteringFontSize : 52;
        cardHeading.color = lettered ? deniedColor : Parchment;
        foreach (var shadow in headingShadows) shadow.enabled = lettered;
        Place(cardHeading.rectTransform, lettered ? .6f : .57f, cardHeading.fontSize, lettered ? .05f : .1f);
        Place(cardLine.rectTransform, lettered ? .47f : .49f, cardLine.fontSize, .1f);
        // The skin's banner behind ACCESS DENIED and THROWN OUT, not the plain "Inside the camp" card.
        if (cardBanner != null) { cardBanner.gameObject.SetActive(lettered); GatekeeperSkin.PlaceBanner(cardBanner, .6f); }
        cardDim.enabled = kind == OutcomeLettering.Kind.Denied;
        cardDim.color = new Color(0, 0, 0, deniedDim);
        // The night watch supplies the actual outcome, including a gate closed again after admission.
        var detail = Controller?.Prompt.EndDetail;
        cardLine.text = string.IsNullOrWhiteSpace(detail) ? line : detail;
        if (lettered) Letter(kind);
        cardGroup.alpha = 0; cardGroup.interactable = cardGroup.blocksRaycasts = false;
        card.SetActive(true);
        // ACCESS DENIED's reason on a parchment bar, fitted once the line is set and shown.
        var skin = GatekeeperSkin.Current;
        if (reasonBar != null && skin != null)
        {
            if (kind == OutcomeLettering.Kind.Denied) GatekeeperSkin.SizePlate(reasonBar, cardLine, cardLine.text, skin.reasonPadding, 0);
            else reasonBar.gameObject.SetActive(false);
        }
    }
    private void HideCard()
    {
        if (card == null) return;
        cardGroup.alpha = 0; cardGroup.interactable = cardGroup.blocksRaycasts = false;
        cardDim.enabled = false;
        card.SetActive(false);
    }
    private void AnimateCard()
    {
        if (card == null || !card.activeSelf) return;
        float alpha = Lettering != null && Lettering.Lingers ? Lettering.Alpha : Mathf.MoveTowards(cardGroup.alpha, 1, Time.unscaledDeltaTime / .5f);
        if (alpha == cardGroup.alpha && cardGroup.interactable == alpha > .5f) return;
        cardGroup.alpha = alpha;
        cardGroup.interactable = cardGroup.blocksRaycasts = alpha > .5f;
    }
    private void BuildCard()
    {
        card = Overlay("End card");
        cardGroup = card.AddComponent<CanvasGroup>();
        cardDim = DimBand(card.transform); // First: behind the text.
        var skin = GatekeeperSkin.Current;
        cardBanner = skin?.Banner(card.transform);
        cardHeading = MakeText(card.transform, "Heading", 52, Parchment, .57f);
        headingShadows = SoftShadow(cardHeading.gameObject);
        if (skin != null) reasonBar = skin.Plate(card.transform, "Reason bar", skin.reasonBarColor);
        cardLine = MakeText(card.transform, "Line", 26, Faded, .49f);
        cardLine.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .8f); // Over the dimmed scene after a refusal.
        cardButton = MakeButton(card.transform, "Try again", "Try again", TryAgain, .38f, new Vector2(220, 48), 24);
        card.SetActive(false);
    }

    // A soft dark band across the middle of the screen, fading out at its top and bottom: legibility for ACCESS DENIED
    // without darkening the subtitle below or Vesper's line above.
    private RawImage DimBand(Transform parent)
    {
        if (dimTexture == null)
        {
            const int height = 64;
            dimTexture = new Texture2D(1, height, TextureFormat.RGBA32, false) { name = "Outcome dim (runtime)", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < height; y++)
            {
                float edge = Mathf.Clamp01(Mathf.Min(y, height - 1 - y) / (height * .32f));
                dimTexture.SetPixel(0, y, new Color(1, 1, 1, edge * edge * (3 - 2 * edge)));
            }
            dimTexture.Apply(false, true);
        }
        var band = new GameObject("Dim", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)) { layer = 5 };
        var rect = (RectTransform)band.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0, .3f); rect.anchorMax = new Vector2(1, .72f); rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = band.GetComponent<RawImage>();
        image.texture = dimTexture; image.raycastTarget = false; image.color = new Color(0, 0, 0, deniedDim); image.enabled = false;
        return image;
    }

    // ---------------------------------------------------------------- Overlay construction (the fade canvas)
    private Font Font => view != null && view.sentence != null && view.sentence.font != null ? view.sentence.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    // A full-screen child of the fade canvas, above the black, so it reads over black and over the scene alike.
    private GameObject Overlay(string name)
    {
        var host = fadeCanvas.gameObject;
        if (host.GetComponent<GraphicRaycaster>() == null) host.AddComponent<GraphicRaycaster>(); // Start and Try again take clicks.
        if (host.GetComponent<CanvasScaler>() == null)
        {
            var scaler = host.AddComponent<CanvasScaler>(); // Sized like the dialogue canvas.
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
        }
        var overlay = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        var rect = (RectTransform)overlay.transform;
        rect.SetParent(host.transform, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        return overlay;
    }

    private Text MakeText(Transform parent, string name, int size, Color color, float height)
    {
        var line = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)) { layer = 5 };
        var rect = (RectTransform)line.transform;
        rect.SetParent(parent, false);
        var text = line.GetComponent<Text>();
        text.font = Font; text.fontSize = size; text.color = color; text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false; text.raycastTarget = false;
        Place(rect, height, size, .1f);
        return text;
    }
    // A line centred at `height` (share of the screen), `margin` in from either side, tall enough for its size.
    private static void Place(RectTransform rect, float height, int size, float margin)
    {
        rect.anchorMin = new Vector2(margin, height); rect.anchorMax = new Vector2(1 - margin, height); rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(0, size * 1.6f);
    }

    // Big lettering's soft shadow: three stacked UI shadows, fainter as they spread, so it reads over the night scene.
    private static Shadow[] SoftShadow(GameObject host)
    {
        var shadows = new Shadow[3];
        for (int i = 0; i < shadows.Length; i++)
        {
            var shadow = shadows[i] = host.AddComponent<Shadow>();
            float spread = 2 + 3.5f * i;
            shadow.effectColor = new Color(0, 0, 0, .4f - .13f * i);
            shadow.effectDistance = new Vector2(spread * .5f, -spread);
            shadow.useGraphicAlpha = true;
        }
        return shadows;
    }

    // A copy of the view's Send button (like Skip opening and Hints), restyled with the view's font; a plain button with
    // a label without the view.
    private Button MakeButton(Transform parent, string name, string label, UnityAction action, float height, Vector2 size, int fontSize)
    {
        Button button;
        if (view != null && view.send != null) button = Instantiate(view.send, parent);
        else
        {
            button = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)) { layer = 5 }.GetComponent<Button>();
            var image = button.GetComponent<Image>(); image.color = new Color(.08f, .10f, .11f, .82f); button.targetGraphic = image;
            var text = MakeText(button.transform, "Label", fontSize, Parchment, .5f);
            var textRect = text.rectTransform; textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one; textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        }
        button.name = name;
        button.transform.SetParent(parent, false);
        button.onClick.RemoveAllListeners(); button.onClick.AddListener(action);
        var rect = button.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, height); rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = Vector2.zero; rect.sizeDelta = size;
        var labelText = button.GetComponentInChildren<Text>(true);
        if (labelText != null)
        {
            labelText.text = label; labelText.font = Font; labelText.fontSize = fontSize; labelText.supportRichText = false;
            labelText.resizeTextForBestFit = false; labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
        }
        button.interactable = true; button.gameObject.SetActive(true);
        GatekeeperSkin.Current?.Dress(button, true, size.y); // Start and Try again are framed.
        return button;
    }

    // Space typed into the reply field is text, not a skip (the field is hidden before the challenge; this keeps it so).
    private bool Typing() => view != null && view.input != null && view.input.isFocused;

    private RoadApproach.Route BuildRoute()
    {
        Vector3 home = atmosphere.HomePosition, face = atmosphere.actor.position + atmosphere.lookOffset;
        Vector3 back = home - face; back.y = 0; // Along the road, away from the gate.
        back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, back);
        Vector3 start = home + back * startBack + Vector3.up * startRise + side * startSide;
        Vector3 arrival = home + back * arrivalBack + Vector3.up * arrivalRise;
        return new RoadApproach.Route
        {
            start = start, control = Vector3.Lerp(start, arrival, .5f), arrival = arrival,
            lookFrom = face + Vector3.up * startLookRise, lookTo = face,
            fieldOfView = walkFieldOfView > 0 ? walkFieldOfView : atmosphere.HomeFieldOfView
        };
    }

    private static void Deselect() { if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null); }

    private void BuildFade()
    {
        var host = new GameObject("Approach fade", typeof(RectTransform)) { layer = 5 };
        host.transform.SetParent(transform, false);
        fadeCanvas = host.AddComponent<Canvas>();
        fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay; fadeCanvas.sortingOrder = 500;
        var black = new GameObject("Black", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = 5 };
        var rect = (RectTransform)black.transform;
        rect.SetParent(host.transform, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        fade = black.GetComponent<Image>(); fade.raycastTarget = false; // Skip stays clickable through the fade.
        Paint();
    }
    private void FadeFromBlack(float seconds) { fadeAlpha = 1; fadeTarget = 0; fadeSeconds = Mathf.Max(.01f, seconds); Paint(); }
    private void FadeToBlack(float seconds) { fadeTarget = 1; fadeSeconds = Mathf.Max(.01f, seconds); }
    // At once to `alpha`, then to `to` over `seconds` (the blow's dip, recovering to a daze).
    private void Dip(float alpha, float to, float seconds) { fadeAlpha = Mathf.Max(fadeAlpha, alpha); fadeTarget = to; fadeSeconds = Mathf.Max(.01f, seconds); Paint(); }
    private void AnimateFade()
    {
        if (fadeAlpha == fadeTarget) return;
        fadeAlpha = Mathf.MoveTowards(fadeAlpha, fadeTarget, Mathf.Min(Time.unscaledDeltaTime, MaxStep) / fadeSeconds);
        Paint();
    }
    private void Paint()
    {
        if (fade == null) return;
        fade.color = new Color(0, 0, 0, fadeAlpha * fadeAlpha * (3 - 2 * fadeAlpha));
        RefreshCanvas();
    }
    // The fade canvas draws while it is black or carries the title, the lettering or a card.
    private void RefreshCanvas()
    {
        if (fadeCanvas == null) return;
        bool on = fadeAlpha > 0 || Shown(titleRoot) || Shown(card) || Shown(banner);
        if (fadeCanvas.enabled != on) fadeCanvas.enabled = on;
    }
    private static bool Shown(GameObject overlay) => overlay != null && overlay.activeSelf;

    // Same construction as the Hints button: a copy of the view's Send button, bottom right, only before the challenge.
    private void RefreshSkip()
    {
        bool show = CanSkip && view != null && view.isActiveAndEnabled && view.send != null;
        if (show && skipButton == null)
        {
            skipButton = Instantiate(view.send, view.transform);
            skipButton.name = "Skip opening";
            skipButton.onClick.RemoveAllListeners(); skipButton.onClick.AddListener(Skip);
            var rect = skipButton.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(.985f, .035f); rect.pivot = new Vector2(1, 0);
            rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(280, 36);
            var label = skipButton.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "Skip opening (Space)"; if (view.sentence != null) label.font = view.sentence.font;
                label.fontSize = 18; label.supportRichText = false; label.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            skipButton.interactable = true;
            GatekeeperSkin.Current?.Dress(skipButton, false, 36);
        }
        if (skipButton != null && skipButton.gameObject.activeSelf != show) skipButton.gameObject.SetActive(show);
    }

    // Procedural footfalls on a 2D source, one per stride, louder at full pace; the camp loops are 3D and swell on their own.
    private void BuildFootsteps()
    {
        var host = new GameObject("Approach footsteps");
        host.transform.SetParent(transform, false);
        steps = host.AddComponent<AudioSource>();
        steps.playOnAwake = false; steps.loop = false; steps.spatialBlend = 0; steps.priority = 120;
        steps.bypassReverbZones = true; steps.dopplerLevel = 0;
        stepClips = new AudioClip[StepVariants];
        for (int i = 0; i < StepVariants; i++)
        {
            var data = ProceduralAudio.RenderFootstep(4271 + i * 7919, StepRate);
            if (data == null || data.Length == 0) continue;
            stepClips[i] = AudioClip.Create("approach_footstep_" + i, data.Length, 1, StepRate, false);
            stepClips[i].SetData(data, 0);
        }
        // The blow and the landing (docs/defeat.md): a low body thud, played lower for the blow and higher for the ground.
        var body = ProceduralAudio.Render(SpiritSound.Thud, 9011, StepRate);
        if (body != null && body.Length > 0) { thud = AudioClip.Create("defeat_thud", body.Length, 1, StepRate, false); thud.SetData(body, 0); }
    }
    private void Step(float pace)
    {
        if (steps == null || stepClips == null || footstepVolume <= 0) return;
        var clip = stepClips[stepIndex++ % stepClips.Length];
        if (clip == null) return;
        steps.pitch = dice.Range(.92f, 1.08f);
        float under = SpiritSignals.SpiritAudible ? .6f : 1; // Under Vesper's voice, like the camp.
        steps.PlayOneShot(clip, Mathf.Clamp01(footstepVolume * Mathf.Lerp(.45f, 1, pace) * dice.Range(.85f, 1) * under));
    }
    private void StopSteps() { if (steps != null) steps.Stop(); }

    // The experience must never cost the encounter: log, put the camera home, take down the title, the lettering and the
    // cards, and start Trola directly. The view then owns every ending (its own Try again and caption).
    private void Fallback(Exception error)
    {
        Debug.LogException(error, this);
        Debug.LogWarning("[Experience] The title, the road approach, the walk into the camp, the strike and the outcome lettering are off for this session; Trola's encounter starts at the gate.", this);
        broken = true;
        try { EndTitle(); EndApproach(); EndEntry(); EndDefeat(); ClearOutcome(); } catch (Exception cleanup) { Debug.LogException(cleanup, this); }
        Title = null; pending = null; RestoreFog();
        if (titleRoot != null) titleRoot.SetActive(false);
        if (atmosphere != null) atmosphere.ClearCinematicPose();
        fadeAlpha = fadeTarget = 0; Paint();
        RestoreDialogue();
        if (skipButton != null) skipButton.gameObject.SetActive(false);
        if (Opens && Controller != null && !Controller.IsSuspended && (Controller.IsOpening || !begun)) Controller.Restart();
        else if (view != null) view.Refresh(); // An entered, expelled or refused ending gets the view's own Try again.
    }

    private void OnDisable()
    {
        if (performer != null) performer.EndWatch();
        RestoreFog();
    }

    private void OnDestroy()
    {
        if (Controller != null) Controller.Restarted -= OnRestarted;
        RestoreDialogue();
        RestoreFog();
        if (atmosphere != null) atmosphere.ClearCinematicPose();
        if (stepClips != null) foreach (var clip in stepClips) if (clip != null) Destroy(clip);
        if (thud != null) Destroy(thud);
        if (dimTexture != null) Destroy(dimTexture);
        if (performer != null) performer.StrikeImpact -= OnStrikeImpact;
        if (Instance == this) Instance = null;
    }
}
