using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class NightWatchRetake
{
    const string Enabled = "NightWatchRetake.Active";
    const string Control = ".context/tmp/night-watch-trola-retake/control";
    const string Report = ".context/tmp/night-watch-trola-retake/editor-state";
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static string lastCommand;
    static EditorWindow gameView;

    static NightWatchRetake()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += state =>
        {
            if (SessionState.GetBool(Enabled, false) && state == PlayModeStateChange.EnteredPlayMode)
                Application.runInBackground = true;
        };
    }

    public static void Prepare()
    {
        SessionState.SetBool(Enabled, true);
        RetakePlayerVoice.Activate();
        var gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView", true);
        gameView = (EditorWindow) ScriptableObject.CreateInstance(gameViewType);
        gameView.ShowUtility();
        gameView.titleContent = new GUIContent("NIGHT WATCH Capture");
        gameView.position = new Rect(64, 92, 1536, 906);
        gameView.Focus();
        SetResolution(gameView);
        File.AppendAllText(Report, "Game View available\n");
    }

    static void SetResolution(EditorWindow window)
    {
        var assembly = typeof(EditorWindow).Assembly;
        var sizesType = assembly.GetType("UnityEditor.GameViewSizes", true);
        var singletonType = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
        var sizes = singletonType.GetProperty("instance").GetValue(null);
        var groupType = assembly.GetType("UnityEditor.GameViewSizeGroupType", true);
        var group = sizesType.GetMethod("GetGroup", Instance).Invoke(sizes, new[] { Enum.Parse(groupType, "Standalone") });
        var groupClass = group.GetType();
        var count = (int)groupClass.GetMethod("GetTotalCount", Instance).Invoke(group, null);
        var get = groupClass.GetMethod("GetGameViewSize", Instance);
        for (int i = 0; i < count; i++)
        {
            var size = get.Invoke(group, new object[] { i });
            var sizeType = size.GetType();
            var width = (int) sizeType.GetProperty("width", Instance).GetValue(size);
            var height = (int) sizeType.GetProperty("height", Instance).GetValue(size);
            if (width != 1920 || height != 1080) continue;
            SelectSize(window, i);
            return;
        }
        var entryType = assembly.GetType("UnityEditor.GameViewSize", true);
        var sizeKind = assembly.GetType("UnityEditor.GameViewSizeType", true);
        var fixedSize = Activator.CreateInstance(entryType, Instance, null,
            new object[] { Enum.Parse(sizeKind, "FixedResolution"), 1920, 1080, "Night Watch capture" }, null);
        groupClass.GetMethod("AddCustomSize", Instance).Invoke(group, new[] { fixedSize });
        SelectSize(window, count);
    }

    static void SelectSize(EditorWindow window, int index)
    {
        window.GetType().GetProperty("selectedSizeIndex", Instance).SetValue(window, index);
        window.Repaint();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Enabled, false) || !File.Exists(Control)) return;
        string command = File.ReadAllText(Control).Trim();
        if (command == lastCommand) return;
        switch (command)
        {
            case "play":
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                EditorApplication.EnterPlaymode();
                break;
            case "start":
                var director = ExperienceDirector.Instance;
                var gatekeeper = UnityEngine.Object.FindAnyObjectByType<GatekeeperController>();
                var spirit = SpiritDirector.Instance;
                if (!EditorApplication.isPlaying || director == null || !director.CanStart ||
                    gatekeeper == null || !gatekeeper.OpeningVoiceSettled ||
                    (spirit != null && !spirit.ApproachReady) || !director.StartFromTitle()) return;
                File.AppendAllText(Report, DateTime.Now.ToString("O") + " start\n");
                break;
            case "stop":
                if (!EditorApplication.isPlaying) return;
                EditorApplication.ExitPlaymode();
                break;
            case "quit":
                EditorApplication.Exit(0);
                break;
            default:
                break;
        }
        lastCommand = command;
    }
}
