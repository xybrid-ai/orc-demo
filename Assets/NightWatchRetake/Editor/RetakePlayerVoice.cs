using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Temporary demo-video helper (untracked; install by copying to Assets/RetakePlayerVoice/Editor/, remove after recording).
// Plays the Gradium player lines from .context/tmp/night-watch-trola-retake/take/take.json aloud and feeds each one to the game as the
// player's answer through PlayerVoiceInput.DebugHear (Whisper, then d1 /choose), exactly as a held Option key would.
//
// Proof:       Unity -batchmode -projectPath <repo> -executeMethod RetakePlayerVoice.Begin -logFile <log>
//              Opens the scene, presses Start itself, takes five screenshots, exits 0 on THROWN OUT, 1 otherwise.
// Performance: armed whenever Play is pressed in the normal Editor (never in batch mode). Press Enter on the title; the
//              helper does the rest and draws nothing. Logs to .context/tmp/night-watch-trola-retake/take-play.txt.
[InitializeOnLoad]
public static class RetakePlayerVoice
{
    const string ProofKey = "RetakePlayerVoice.Proof";
    const string TakeDir = ".context/tmp/night-watch-trola-retake/take", ProofLog = ".context/tmp/night-watch-trola-retake/take.txt", PlayLog = ".context/tmp/night-watch-trola-retake/take-play.txt";
    const string ShotPrefix = ".context/tmp/night-watch-trola-retake/take-";
    const double Beat = .6, VesperQuiet = .8, PreRoll = .3;
    const int Attempts = 2;

    [Serializable] class Line { public string file, node, target, text; public float seconds, inputStart, inputEnd; public bool bakedClick; }
    [Serializable] class Take { public Line[] lines; }

    sealed class Wait { public Func<bool> until; public double deadline; public string what; public bool soft; }
    static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    static Wait waiting;
    static bool proof, armed, done, decided;
    static string log;
    static double started;
    static readonly object Holder = new object();
    static AudioSource source;
    // Observed state, logged on change.
    static string lastTrola, lastPlayerLine, lastNode, lastChoice, lastTranscript;
    static int lastPatience = -1;
    static OutcomeLettering.Kind lastOutcome;
    static GatekeeperEnding lastEnding;
    static bool lastDefeated;
    static SpiritVoice hookedVoice;
    static GatekeeperController hookedController;
    static int restarts;
    static double hearableAt; // PlayerVoiceInput refuses DebugHear during its d1 /choose backoff.

    static double T => EditorApplication.timeSinceStartup;
    static GatekeeperController C => UnityEngine.Object.FindAnyObjectByType<GatekeeperController>();
    static ExperienceDirector D => ExperienceDirector.Instance;
    static GatekeeperView V => UnityEngine.Object.FindAnyObjectByType<GatekeeperView>();
    static PlayerVoiceInput P => C != null ? C.GetComponent<PlayerVoiceInput>() : null;
    static SpiritDirector S => SpiritDirector.Instance;

    static RetakePlayerVoice()
    {
        if (SessionState.GetBool("NightWatchRetake.Active", false)) Activate();
    }

    public static void Activate()
    {
        // This session uses the staged performance. Detach the repository's default performance callbacks.
        var original = typeof(DemoPlayerVoice);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(original.TypeHandle);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var tick = (EditorApplication.CallbackFunction)original.GetMethod("Tick", flags)
            .CreateDelegate(typeof(EditorApplication.CallbackFunction));
        var playMode = (Action<PlayModeStateChange>)original.GetMethod("OnPlayMode", flags)
            .CreateDelegate(typeof(Action<PlayModeStateChange>));
        EditorApplication.update -= tick;
        EditorApplication.playModeStateChanged -= playMode;
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged -= OnPlayMode; EditorApplication.playModeStateChanged += OnPlayMode;
    }

    // ------------------------------------------------------------------------------------------------ entry points
    public static void Begin()
    {
        var take = Load(out string problem);
        File.WriteAllText(ProofLog, "");
        if (take == null) { File.AppendAllText(ProofLog, "FAIL " + problem + "\n"); EditorApplication.Exit(1); return; }
        EditorSceneManager.OpenScene("Assets/XybridAvatarDemo/GoblinSpeakingDemo.unity");
        File.AppendAllText(ProofLog, "Unity " + Application.unityVersion + ", " + take.lines.Length + " player lines, proof mode\n");
        SessionState.SetBool(ProofKey, true);
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode) { Reset(); Arm(); }
        else if (change == PlayModeStateChange.ExitingPlayMode) { if (armed && !done) Mark("Play stopped"); Reset(); armed = false; decided = false; }
    }

    // Once per Play session: the proof when Begin asked for it, otherwise the performance (never in batch mode).
    static void Arm()
    {
        decided = true;
        proof = SessionState.GetBool(ProofKey, false);
        armed = proof || !Application.isBatchMode;
        if (!armed) return;
        log = proof ? ProofLog : PlayLog;
        if (!proof) File.WriteAllText(log, "");
        started = T;
        Mark((proof ? "Proof" : "Performance") + " mode armed, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        if (!proof) Debug.Log("[Demo voice] Armed: press Enter on the title, then hands off until THROWN OUT. Log: " + PlayLog);
    }

    static void Reset()
    {
        stack.Clear(); waiting = null; done = false; source = null; restarts = 0; hearableAt = 0;
        lastTrola = lastPlayerLine = lastNode = lastChoice = lastTranscript = null; lastPatience = -1;
        lastOutcome = OutcomeLettering.Kind.None; lastEnding = GatekeeperEnding.None; lastDefeated = false;
        if (hookedVoice != null) hookedVoice.LineStarted -= OnVesper;
        if (hookedController != null) hookedController.Restarted -= OnRestarted;
        hookedVoice = null; hookedController = null;
    }

    static void Mark(string s)
    {
        string line = "[" + (T - started).ToString("0.00").PadLeft(7) + "] " + s;
        if (log != null) File.AppendAllText(log, line + "\n");
        if (!proof) Debug.Log("[Demo voice] " + line);
    }
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static Wait Until(Func<bool> c, double timeout, string what, bool soft = false) => new Wait { until = c, deadline = T + timeout, what = what, soft = soft };
    static Wait Seconds(double s) { double end = T + s; return new Wait { until = () => T >= end, deadline = end + 5, what = "sleep" }; }

    static void Finish(int code)
    {
        done = true; stack.Clear(); waiting = null;
        if (!proof) return; // Performance mode never stops the Editor.
        SessionState.SetBool(ProofKey, false);
        EditorApplication.Exit(code);
    }

    // ------------------------------------------------------------------------------------------------ the loop
    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
        if (!decided) { Reset(); Arm(); } // In case the play-mode event came before this class was loaded.
        if (!armed || done) return;
        try
        {
            Observe();
            if (stack.Count == 0 && waiting == null)
            {
                if (D == null || C == null || V == null || P == null) return;
                stack.Push(Flow());
            }
            if (waiting != null)
            {
                if (!waiting.until())
                {
                    if (T <= waiting.deadline) return;
                    if (!waiting.soft) throw new Exception("Timeout waiting for " + waiting.what + " (" + Describe() + ")");
                    Mark("Gave up waiting for " + waiting.what + "; going on");
                }
                waiting = null;
            }
            while (stack.Count > 0)
            {
                var top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                if (top.Current is IEnumerator nested) { stack.Push(nested); continue; }
                if (top.Current is Wait w) { waiting = w; return; }
                return; // null: next tick
            }
            Mark("PASS");
            Finish(0);
        }
        catch (Exception e)
        {
            Mark("FAIL " + e.Message);
            if (proof) Mark(e.ToString());
            else Debug.LogWarning("[Demo voice] Stopped: " + e.Message + ". Press Try again (or restart Play) to retake from the first line.");
            ReleaseInput();
            Finish(1);
        }
    }

    static string Describe()
    {
        var c = C; var p = P;
        return "state " + c?.State + ", node " + c?.Prompt.NightNode + ", accepts " + c?.AcceptsChoice + ", settling " + c?.IsSettling
            + ", patience " + c?.Patience + ", voice " + p?.State + ", Vesper " + (S == null ? "absent" : S.IsAdvising + "/" + S.Voice?.IsSpeaking)
            + ", text '" + c?.CurrentText + "'";
    }

    // Every beat worth timing in the edit, logged when it changes.
    static void Observe()
    {
        var c = C; var d = D; var v = V; var p = P; var s = S;
        if (c == null) return;
        if (hookedController != c) { if (hookedController != null) hookedController.Restarted -= OnRestarted; hookedController = c; c.Restarted += OnRestarted; }
        if (s != null && s.Voice != null && hookedVoice != s.Voice) { if (hookedVoice != null) hookedVoice.LineStarted -= OnVesper; hookedVoice = s.Voice; hookedVoice.LineStarted += OnVesper; }
        if (c.State == GatekeeperController.Phase.Speaking && c.CurrentText != lastTrola && !string.IsNullOrEmpty(c.CurrentText)) { lastTrola = c.CurrentText; Mark("Trola: " + lastTrola); }
        string node = c.Prompt.NightNode;
        if (node != lastNode) { lastNode = node; Mark("Node " + (string.IsNullOrEmpty(node) ? "(none)" : node)); }
        if (c.Patience != lastPatience) { lastPatience = c.Patience; Mark("Patience " + lastPatience); }
        if (v != null && v.playerLine != null && v.playerLine.text != lastPlayerLine) { lastPlayerLine = v.playerLine.text; if (lastPlayerLine.Length > 0) Mark("Shown: " + lastPlayerLine); }
        if (p != null && p.LastTranscript != lastTranscript) { lastTranscript = p.LastTranscript; if (lastTranscript.Length > 0) Mark("Heard: \"" + lastTranscript + "\""); }
        if (p != null && p.LastChoice != lastChoice) { lastChoice = p.LastChoice; if (lastChoice.Length > 0) Mark("Choice: " + lastChoice); }
        if (d != null && d.OutcomeShowing != lastOutcome) { lastOutcome = d.OutcomeShowing; Mark("Lettering " + (lastOutcome == OutcomeLettering.Kind.None ? "off" : d.OutcomeHeading)); }
        if (d != null && d.IsDefeated != lastDefeated) { lastDefeated = d.IsDefeated; if (lastDefeated) Mark("Struck: viewpoint knocked down"); }
        if (c.Ending != lastEnding) { lastEnding = c.Ending; Mark("Ending " + lastEnding + (string.IsNullOrEmpty(c.Prompt.EndDetail) ? "" : ": " + c.Prompt.EndDetail)); }
    }
    static void OnVesper(SpiritCue cue) { if (armed && !done) Mark("Vesper: " + cue.Text); }
    // Try again replays the take from the first line in performance mode, also after a finished or stopped take.
    // The proof never restarts.
    static void OnRestarted()
    {
        if (!armed || done && proof) return;
        restarts++;
        Mark("Restarted (" + restarts + ")");
        ReleaseInput();
        if (proof) return; // Flow's own checks fail the proof.
        stack.Clear(); waiting = null; done = false; hearableAt = 0;
    }

    // ------------------------------------------------------------------------------------------------ the take
    static IEnumerator Flow()
    {
        var take = Load(out string problem);
        Check(take != null, problem);
        var clips = new AudioClip[take.lines.Length];
        var heard = new float[take.lines.Length][];
        var baked = new bool[take.lines.Length];
        for (int i = 0; i < take.lines.Length; i++) clips[i] = Clip(take.lines[i], out heard[i], out baked[i]);
        if (source != null) UnityEngine.Object.Destroy(source.gameObject); // A restart replays the take with a fresh source.
        source = new GameObject("Demo player voice").AddComponent<AudioSource>();
        source.playOnAwake = false; source.spatialBlend = 0; source.volume = 1; source.priority = 0; source.ignoreListenerPause = true;
        Mark("Loaded " + clips.Length + " clips");

        var d = D; var c = C;
        int restartsBefore = restarts;
        if (proof)
        {
            yield return Until(() => d.CanStart && c.OpeningVoiceSettled && (S == null || S.ApproachReady), 90, "title and voices ready");
            yield return Seconds(1);
            Check(d.StartFromTitle(), "StartFromTitle refused");
            Mark("Start pressed");
            restartsBefore = restarts;
        }
        else Mark("Waiting for the encounter (press Enter on the title)");

        for (int i = 0; i < take.lines.Length; i++)
            yield return Say(take.lines[i], clips[i], heard[i], baked[i], i);

        // The threat ends in the strike and THROWN OUT.
        yield return Until(() => D.IsDefeated, 40, "strike");
        if (proof) { yield return Seconds(1.5); Shot("ground"); }
        yield return Until(() => D.CardShown && D.OutcomeShowing == OutcomeLettering.Kind.ThrownOut && D.OutcomeAlpha > .97f, 40, "THROWN OUT");
        // The game already accepts Try again. Hold only the recording for Vesper's last line and subtitle fade.
        yield return Until(() => S == null || S.ReactionCue == null, 20, "Vesper on the card");
        yield return Seconds(.5);
        if (proof) Shot("thrown-out");
        Check(C.Ending == GatekeeperEnding.Expelled, "Ending " + C.Ending);
        Mark("Take complete: " + C.Ending + ", " + D.OutcomeHeading);
        if (proof) Check(restarts == restartsBefore, "Restarted during the proof");
    }

    static bool Ready(string node)
    {
        var c = C; var p = P;
        return c != null && p != null && c.Prompt.NightNode == node && c.AcceptsChoice && c.State == GatekeeperController.Phase.AwaitingInput
            && !c.IsSettling && !c.IsSuspended && p.State == PlayerVoiceInput.Status.Ready && T >= hearableAt;
    }
    // The view's hint preview starts as Vesper ends (or two frames after a checkpoint without advice) and fades out
    // after about 2.7-3.5 s; answering earlier would cut the row off mid-preview.
    static bool HintsShowing()
    {
        var v = V;
        if (v == null || v.choiceRow == null) return false;
        foreach (Transform child in v.choiceRow)
        {
            if (!child.gameObject.activeSelf) continue;
            var group = child.GetComponent<CanvasGroup>();
            if (group != null && group.alpha > .01f) return true;
        }
        return false;
    }
    // GatekeeperView appends an Editor-only " (defeat)" to the threat button; a player build never shows it.
    static void PlainThreatLabel()
    {
        var c = C; var v = V;
        if (c == null || v == null || v.choiceRow == null) return;
        foreach (var choice in c.CurrentChoices)
            if (choice != null && choice.target == "threaten")
                foreach (Transform b in v.choiceRow)
                    if (b.name == "Choice " + choice.label)
                    {
                        var text = b.GetComponentInChildren<UnityEngine.UI.Text>(true);
                        if (text != null && text.text != choice.label) text.text = choice.label;
                    }
    }
    static bool VesperBusy() { var s = S; return s != null && (s.IsAdvising || s.IsReacting || s.IsWarning || s.Voice != null && s.Voice.IsSpeaking); }

    static IEnumerator Say(Line line, AudioClip clip, float[] heard, bool bakedClick, int index)
    {
        for (int attempt = 1; ; attempt++)
        {
            yield return Until(() => Ready(line.node), proof ? 150 : index == 0 ? 1e6 : 240, "ready at " + line.node);
            Mark("Ready at " + line.node + " (attempt " + attempt + ")");
            if (proof && index == 0 && attempt == 1) Shot("challenge");
            // A player listens to Vesper first: her advice, reactions and gate line land before the answer.
            double quietSince = T;
            yield return Until(() => { if (VesperBusy() || !Ready(line.node)) quietSince = T; return T - quietSince >= VesperQuiet; }, 45, "Vesper to finish at " + line.node, soft: true);
            double previewFrom = T; bool seen = false;
            yield return Until(() => { bool showing = HintsShowing(); seen |= showing; return !showing && (seen || T - previewFrom > 1.2); }, 6, "hint preview to fade at " + line.node, soft: true);
            yield return Seconds(Beat);
            if (!Ready(line.node)) { Mark("Moment passed at " + line.node + "; waiting again"); attempt--; continue; }

            // What a key press does first: fade Vesper, take the buttons, hold the idle clock.
            var c = C; var v = V; var p = P;
            S?.InterruptAdvice();
            c.HoldIdle(Holder);
            PlainThreatLabel();
            double windowStart = Mathf.Max(0, line.inputStart);
            double windowEnd = line.inputEnd > 0 ? Mathf.Min(clip.length, line.inputEnd) : clip.length;
            if (windowEnd <= windowStart) windowEnd = clip.length;
            if (windowStart <= 0)
            {
                v.SetChoiceInputBusy(true);
                p.BeginScriptedInput(!bakedClick); // the same press click, indicator and duck as a held Option key
            }
            source.clip = clip; source.Play();
            double from = T;
            Mark("Player line " + (index + 1) + " starts: \"" + line.text + "\" (" + clip.length.ToString("0.00") + " s)");
            if (windowStart > 0)
            {
                yield return Until(() => T - from >= windowStart, windowStart + 5, "aside playback");
                v.SetChoiceInputBusy(true);
                p.BeginScriptedInput(!bakedClick);
                Mark("In-character speech input begins" + (bakedClick ? " (press click is baked into the recording)" : ""));
            }
            yield return Until(() => T - from >= windowEnd, Math.Max(windowStart, windowEnd) + 5, "player input window");
            p.EndScriptedInput(true); // release click and indicator exactly at the recording's input end
            if (windowEnd < clip.length - .001) yield return Until(() => T - from >= clip.length, clip.length + 5, "player line playback");
            Mark("Player line " + (index + 1) + " ends");

            PlainThreatLabel();
            string choiceBefore = p.LastChoice; int turnsBefore = c.Turns;
            bool taken = c.Prompt.NightNode == line.node && c.AcceptsChoice && p.DebugHear(heard, 1, clip.frequency);
            c.ReleaseIdle(Holder); // DebugHear holds the clock itself from here.
            if (!taken)
            {
                v.SetChoiceInputBusy(false);
                Mark("DebugHear refused at " + c.Prompt.NightNode + " (" + Describe() + ")");
                Check(attempt < Attempts, "Line " + (index + 1) + " not taken after " + attempt + " attempts");
                continue;
            }
            yield return Until(() => p.LastChoice != choiceBefore, 25, "d1 reading of line " + (index + 1), soft: true);
            bool read = p.LastChoice != choiceBefore;
            bool chosen = read && p.LastChoice.Contains(" → ") && !p.LastChoice.Contains("→ Unclear")
                && !p.LastChoice.Contains("→ OffTopic") && !p.LastChoice.Contains("→ OutOfWorld") && !p.LastChoice.Contains("→ Neutral")
                && !p.LastChoice.Contains("→ Trola moved on");
            if (chosen && !p.LastChoice.Contains("(d1 " + line.target + " "))
            {
                Mark("Off route at " + line.node + ": wanted " + line.target + ", got " + p.LastChoice);
                if (!proof) Debug.LogWarning("[Demo voice] Off route at " + line.node + " (wanted " + line.target + "). Press Try again to retake from the first line.");
                throw new Exception("Off route at " + line.node);
            }
            // d1 unreachable or slow: PlayerVoiceInput backs off for 5 s (30 s after a 404) and refuses DebugHear meanwhile.
            if (read && p.LastChoice.StartsWith("No action")) hearableAt = T + (p.LastChoice.Contains("restart serve_decisions") ? 30.5 : 5.5);
            if (proof && index == 0 && attempt == 1 && chosen) Shot("lit-shelter");
            if (chosen)
            {
                yield return Until(() => C.Turns != turnsBefore || C.Prompt.NightNode != line.node || C.Ending != GatekeeperEnding.None, 15, "choice taken at " + line.node);
                Mark("Line " + (index + 1) + " taken at " + line.node + " (patience " + C.Patience + ")");
                if (line.node == "shelter.beds")
                {
                    yield return Until(() => D.OutcomeShowing == OutcomeLettering.Kind.Granted, 60, "ACCESS GRANTED");
                    if (proof) { yield return Seconds(1.6); Shot("access-granted"); }
                }
                yield break;
            }
            Mark("Line " + (index + 1) + " not chosen (" + (p.LastChoice == choiceBefore ? "no reading" : p.LastChoice) + ")");
            Check(attempt < Attempts, "Line " + (index + 1) + " not chosen after " + attempt + " attempts");
        }
    }

    static void ReleaseInput()
    {
        var c = C; var v = V; var p = P;
        if (source != null) source.Stop();
        if (p != null) p.EndScriptedInput(false); // cancellation or teardown: no closing click, no stuck indicator
        if (c != null) c.ReleaseIdle(Holder);
        if (v != null) v.SetChoiceInputBusy(false);
    }

    // ------------------------------------------------------------------------------------------------ audio
    static Take Load(out string problem)
    {
        problem = null;
        string path = Path.Combine(TakeDir, "take.json");
        if (!File.Exists(path)) { problem = "Missing " + path; return null; }
        var take = JsonUtility.FromJson<Take>("{\"lines\":" + File.ReadAllText(path) + "}");
        if (take?.lines == null || take.lines.Length == 0) { problem = "No lines in " + path; return null; }
        foreach (var line in take.lines)
            if (!File.Exists(Path.Combine(TakeDir, line.file))) { problem = "Missing " + line.file; return null; }
        return take;
    }

    // The clip as played aloud, and as heard: the same samples after a pre-roll of silence, like a key press.
    static AudioClip Clip(Line line, out float[] heard, out bool bakedClick)
    {
        bakedClick = false; heard = null;
        byte[] wav = File.ReadAllBytes(Path.Combine(TakeDir, line.file));
        Check(wav.Length > 44 && System.Text.Encoding.ASCII.GetString(wav, 0, 4) == "RIFF", line.file + " is not a WAV");
        int p = 12, channels = 0, rate = 0, bits = 0, data = -1, bytes = 0;
        while (p + 8 <= wav.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(wav, p, 4); int size = BitConverter.ToInt32(wav, p + 4);
            if (id == "fmt ") { channels = BitConverter.ToInt16(wav, p + 10); rate = BitConverter.ToInt32(wav, p + 12); bits = BitConverter.ToInt16(wav, p + 22); }
            else if (id == "data") { data = p + 8; bytes = Math.Min(size, wav.Length - data); break; }
            p += 8 + size + (size & 1);
        }
        Check(channels == 1 && bits == 16 && rate > 0 && data > 0, line.file + ": need mono 16-bit PCM, got " + channels + " ch " + bits + " bit");
        int count = bytes / 2, pad = (int)(PreRoll * rate);
        var samples = new float[count];
        for (int i = 0; i < count; i++) samples[i] = BitConverter.ToInt16(wav, data + i * 2) / 32768f;
        bakedClick = line.bakedClick || (line.inputStart > 0 && HasBakedClick(samples, rate, line.inputStart));
        int inputFirst = Mathf.RoundToInt(line.inputStart * rate);
        int inputLast = line.inputEnd > 0 ? Mathf.RoundToInt(line.inputEnd * rate) : count;
        Check(inputFirst >= 0 && inputFirst < inputLast && inputLast <= count, line.file + ": invalid speech input window");
        int inputCount = inputLast - inputFirst;
        heard = new float[pad + inputCount];
        Array.Copy(samples, inputFirst, heard, pad, inputCount);
        var clip = AudioClip.Create("Player " + line.file, count, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    // An older recording could carry its own simulated press click in the quiet gap just before the in-character
    // window. Detect that short transient so the game's shared feedback does not play a second click on top of it.
    internal static bool HasBakedClick(float[] samples, int rate, float inputStart)
    {
        if (samples == null || samples.Length == 0 || inputStart <= 0) return false;
        int end = Mathf.Clamp(Mathf.RoundToInt(inputStart * rate), 0, samples.Length);
        int from = Mathf.Max(0, end - Mathf.RoundToInt(.28f * rate));
        float peak = 0;
        for (int i = from; i < end; i++) peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
        if (peak < .02f) return false;
        int tail = Mathf.Max(0, end - Mathf.RoundToInt(.06f * rate));
        float tailPeak = 0;
        for (int i = tail; i < end; i++) tailPeak = Mathf.Max(tailPeak, Mathf.Abs(samples[i]));
        return tailPeak < peak * .25f;
    }

    // ------------------------------------------------------------------------------------------------ screenshots
    // From NightWatchInterfaceConfirmation: the portrait camera, then the overlay canvases through a temporary UI camera.
    static void Shot(string name)
    {
        try
        {
            var cam = UnityEngine.Object.FindAnyObjectByType<TrolaAtmosphere>().portraitCamera;
            const int w = 1600, h = 900;
            var sceneRt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var uiRt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            float aspect = cam.aspect; var prev = cam.targetTexture;
            cam.targetTexture = sceneRt; cam.aspect = w / (float)h; cam.Render();
            cam.targetTexture = prev; cam.aspect = aspect; cam.ResetAspect();
            var scene = Read(sceneRt, w, h);
            var uiCam = new GameObject("Shot UI camera").AddComponent<Camera>();
            uiCam.cullingMask = 1 << 5; uiCam.clearFlags = CameraClearFlags.SolidColor; uiCam.backgroundColor = new Color(0, 0, 0, 0);
            uiCam.orthographic = true; uiCam.nearClipPlane = .01f; uiCam.farClipPlane = 100; uiCam.targetTexture = uiRt; uiCam.allowHDR = false;
            var canvases = new List<Canvas>(); var dialogue = new List<Canvas>();
            foreach (var cv in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!cv.isRootCanvas || !cv.enabled) continue;
                if (cv.renderMode == RenderMode.ScreenSpaceOverlay) canvases.Add(cv);
                else if (cv.renderMode == RenderMode.ScreenSpaceCamera && cv.gameObject.layer == 5) dialogue.Add(cv);
            }
            var saved = new List<(Camera, float)>();
            foreach (var cv in dialogue) { saved.Add((cv.worldCamera, cv.planeDistance)); cv.worldCamera = uiCam; cv.planeDistance = 20; }
            foreach (var cv in canvases) { cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = uiCam; cv.planeDistance = 10; }
            Canvas.ForceUpdateCanvases(); V?.Refresh(); Canvas.ForceUpdateCanvases();
            uiCam.Render();
            var ui = Read(uiRt, w, h);
            foreach (var cv in canvases) { cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.worldCamera = null; }
            for (int i = 0; i < dialogue.Count; i++) { dialogue[i].worldCamera = saved[i].Item1; dialogue[i].planeDistance = saved[i].Item2; }
            UnityEngine.Object.DestroyImmediate(uiCam.gameObject);
            var px = scene.GetPixels(); var top = ui.GetPixels();
            for (int i = 0; i < px.Length; i++)
            {
                float a = Mathf.Sqrt(Mathf.Clamp01(top[i].a));
                px[i] = new Color(top[i].r + px[i].r * (1 - a), top[i].g + px[i].g * (1 - a), top[i].b + px[i].b * (1 - a), 1);
            }
            scene.SetPixels(px); scene.Apply();
            File.WriteAllBytes(ShotPrefix + name + ".png", scene.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(scene); UnityEngine.Object.DestroyImmediate(ui);
            RenderTexture.ReleaseTemporary(sceneRt); RenderTexture.ReleaseTemporary(uiRt);
            Mark("Screenshot " + name);
        }
        catch (Exception e) { Mark("Screenshot " + name + " failed: " + e.Message); }
    }
    static Texture2D Read(RenderTexture rt, int w, int h)
    {
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        RenderTexture.active = null;
        return tex;
    }
}
