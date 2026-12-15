using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Builds only the demo set. Licensed prefabs/textures stay in the local project.
public static partial class XybridVillageGateScene
{
    private const string Demo = "Assets/XybridAvatarDemo";
    private const string Pack = "Assets/Synty/PolygonGoblinWarCamp/Prefabs/";
    private const string Materials = Demo + "/Materials/VillageGate";
    private static readonly Dictionary<Material, Material> converted = new Dictionary<Material, Material>();

    [MenuItem("Xybrid/Avatar Demo/Build Fortified Village Gate")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before building the set.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != Demo + "/GoblinSpeakingDemo.unity") throw new InvalidOperationException("Open GoblinSpeakingDemo first.");
        var keeper = UnityEngine.Object.FindFirstObjectByType<GatekeeperController>();
        var camera = Camera.main;
        if (keeper == null || camera == null) throw new InvalidOperationException("Configure the gatekeeper encounter first.");
        foreach (var path in new[] { "Buildings/SM_Bld_Gate_01", "Buildings/SM_Bld_Tower_01", "Buildings/SM_Bld_Log_Wall_01", "Environment/SM_Env_Ground_Dirt_Flat_01" })
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Pack + path + ".prefab") == null)
                throw new InvalidOperationException("Finish importing Goblin War Camp: " + path);
        if (Shader.Find("Universal Render Pipeline/Lit") == null) throw new InvalidOperationException("This set requires URP.");

        EnsureFolder(Demo + "/Materials"); EnsureFolder(Materials);
        converted.Clear();
        Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName("Build fortified village gate");
        foreach (string name in new[] { "Gatekeeper Set", "Village Gate Set" })
        {
            var old = GameObject.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old);
        }
        var root = new GameObject("Village Gate Set");
        Undo.RegisterCreatedObjectUndo(root, "Build village entrance");
        var architecture = Group("Fortifications", root.transform);
        var camp = Group("Village beyond the gate", root.transform);
        var terrain = Group("Approach and ground", root.transform);
        var details = Group("Banners and torchlight", root.transform);

        var gate = Place("Buildings/SM_Bld_Gate_01", "Village double gate", architecture, new Vector3(0, 0, -5.2f), .40f);
        var barrier = Undo.AddComponent<GatekeeperBarrier>(root);
        barrier.gatekeeper = keeper;
        barrier.hinge = gate.transform.Find("SM_Bld_Gate_01_Door_01");
        barrier.secondHinge = gate.transform.Find("SM_Bld_Gate_01_Door_02");
        if (barrier.hinge == null || barrier.secondHinge == null) throw new InvalidOperationException("Gate prefab needs both door pivots.");

        for (int side = -1; side <= 1; side += 2)
        {
            Place("Buildings/SM_Bld_Tower_01", side < 0 ? "West watchtower" : "East watchtower", architecture, new Vector3(side * 3.65f, 0, -7.1f), .42f);
            Place("Buildings/SM_Bld_Log_Wall_01", "Inner palisade " + side, architecture, new Vector3(side * 3.35f, 0, -5.45f), .75f);
            Place("Buildings/SM_Bld_Log_Wall_02", "Outer palisade " + side, architecture, new Vector3(side * 6.7f, 0, -5.7f), .75f, side * -6);
            Place("Props/SM_Prop_Defence_Spikes_01", "Defensive stakes " + side, architecture, new Vector3(side * 4.9f, 0, -3.7f), .45f, side * 10);
            Place("Buildings/Parts/SM_Bld_Part_Banner_04", "Watchtower standard " + side, details, new Vector3(side * 3.65f, 3.85f, -6.12f), .60f);
            Place("Props/SM_Prop_Torch_01", "Gate torch " + side, details, new Vector3(side * 2.22f, 0, -3.95f), .40f);
            Fire("Torch flame " + side, details, new Vector3(side * 2.22f, 2.38f, -3.95f), 1);
            Place("Buildings/SM_Bld_Tent_Medium_01", "Village tent " + side, camp, new Vector3(side * 3.7f, 0, -12), .65f, side * 12);
            Place("Environment/SM_Env_Tree_Marsh_02", "Village tree " + side, camp, new Vector3(side * 9, 0, -18), .65f, side * 25);
            Place("Environment/SM_Env_Rock_02", "Approach boulder " + side, terrain, new Vector3(side * 2.65f, 0, -.4f), .40f, side * 22);
            Place("Environment/SM_Env_Grass_Preset_01", "Roadside grass " + side, terrain, new Vector3(side * 3.8f, 0, -.7f), .20f, side * 40);
            Place("Environment/SM_Env_Grass_Preset_02", "Wall grass " + side, terrain, new Vector3(side * 5.1f, 0, -3.8f), .25f);
        }
        Place("Buildings/Parts/SM_Bld_Part_Banner_01", "Gate crest", details, new Vector3(0, 3.87f, -4.54f), .50f);
        Place("Props/SM_Prop_Barrel_01", "Toll provisions", details, new Vector3(-1.5f, 0, -2.5f), .45f, -15);
        Place("Props/SM_Prop_Crate_02", "Supply crate", details, new Vector3(-1.9f, 0, -2.65f), .40f, 12);
        Place("Props/SM_Prop_Camp_Fire_01", "Village campfire", camp, new Vector3(1, 0, -10), .55f);
        Fire("Village campfire flame", camp, new Vector3(1, .25f, -10), 1.4f);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        Undo.RegisterCreatedObjectUndo(ground, "Create surrounding ground");
        ground.name = "Surrounding earth"; ground.transform.SetParent(terrain, false);
        ground.transform.position = new Vector3(0, -.10f, -10); ground.transform.localScale = new Vector3(8, 1, 8);
        ground.GetComponent<Renderer>().sharedMaterial = SolidMaterial("Earth", new Color(.24f, .28f, .19f));
        var dirt = Place("Environment/SM_Env_Ground_Dirt_Flat_01", "Worn gate approach", terrain, new Vector3(7.5f, -.025f, 5), 3);
        dirt.transform.localScale = new Vector3(3, .10f, 3);
        PrefabUtility.RecordPrefabInstancePropertyModifications(dirt.transform);
        for (int i = 0; i < 5; i++)
            Place("Environment/SM_Env_Road_Planks_Straight_01", "Plank path " + i, terrain, new Vector3(0, .012f, 1 - i * 2.35f), .55f);

        var backdrop = GameObject.Find("Studio Backdrop");
        if (backdrop != null) { Undo.RecordObject(backdrop, "Replace studio backdrop"); backdrop.SetActive(false); }
        Undo.RecordObject(camera, "Frame village encounter"); Undo.RecordObject(camera.transform, "Frame village encounter");
        camera.transform.position = new Vector3(0, 1.46f, 3.25f);
        camera.transform.rotation = Quaternion.LookRotation(new Vector3(0, 1.48f, 0) - camera.transform.position);
        camera.fieldOfView = 38; camera.clearFlags = CameraClearFlags.Skybox;
        camera.backgroundColor = new Color(.45f, .54f, .58f);
        ConfigureLight("Key", new Color(1, .88f, .70f), 1.65f, new Vector3(38, 145, 0));
        ConfigureLight("Fill", new Color(.58f, .72f, .89f), .42f, new Vector3(16, 305, 0));
        ConfigureLight("Rim", new Color(1, .76f, .44f), .65f, new Vector3(28, 12, 0));
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.43f, .50f, .57f);
        RenderSettings.ambientEquatorColor = new Color(.27f, .29f, .25f);
        RenderSettings.ambientGroundColor = new Color(.16f, .14f, .11f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(.46f, .53f, .55f); RenderSettings.fogDensity = .018f;
        RenderSettings.skybox = Sky();
        keeper.character.EvaluateAt(-1, 0);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        Debug.Log("[Village Gate] Fortifications, twin doors, camp, approach, and lighting saved.");
        if (GameObject.Find("Dusk Atmosphere") != null) XybridDuskScene.Apply();
    }

    // The scene keeps Trola at his portrait mark. The watch post and the clip are only used on the way in.
    [MenuItem("Xybrid/Avatar Demo/Build Road Approach")]
    public static void BuildRoadApproach()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before building the road.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != Demo + "/GoblinSpeakingDemo.unity") throw new InvalidOperationException("Open GoblinSpeakingDemo first.");
        var set = GameObject.Find("Village Gate Set");
        if (set == null) throw new InvalidOperationException("Build the fortified village gate first.");
        foreach (var path in new[] { "Environment/SM_Env_Road_Planks_Straight_01", "Environment/SM_Env_Grass_Preset_01", "Environment/SM_Env_Grass_Preset_02", "Environment/SM_Env_Rock_02",
            "Buildings/Parts/SM_Bld_Part_Banner_04", "Buildings/SM_Bld_Log_Wall_02", "Buildings/SM_Bld_Tent_Medium_01", "Props/SM_Prop_Seat_01", "Props/SM_Prop_Mug_01",
            "Props/SM_Prop_Pot_01", "Props/SM_Prop_Bedroll_01", "Props/SM_Prop_Barrel_01", "Props/SM_Prop_Crate_02", "Props/SM_Prop_Torch_01", "Props/SM_Prop_Camp_Fire_01" })
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Pack + path + ".prefab") == null)
                throw new InvalidOperationException("Finish importing Goblin War Camp: " + path);
        var performer = UnityEngine.Object.FindAnyObjectByType<GatekeeperPerformer>();
        var view = UnityEngine.Object.FindAnyObjectByType<GatekeeperView>();
        var villageFire = GameObject.Find("Village campfire flame");
        if (performer == null || villageFire == null) throw new InvalidOperationException("Set up Trola and the campfire first.");
        var walk = CampClip(MotionFolder + "Locomotion/Walk/A_MOD_BL_Walk_F_Masc.fbx");
        converted.Clear();
        Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName("Build road approach");
        Undo.RecordObject(performer, "Stage the gate watch");
        if (view != null)
        {
            Undo.RecordObject(view, "Show the road before dialogue");
            view.dialogueShade = view.transform.Find("Bottom gradient")?.GetComponent<UnityEngine.UI.Image>();
        }
        var old = set.transform.Find("Road approach");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var road = Group("Road approach", set.transform);
        // Broader boards on the exposed part of the walk. Keep the path through the doors in place.
        var terrain = set.transform.Find("Approach and ground");
        for (int i = 0; i < 3; i++)
        {
            var plank = terrain.Find("Plank path " + i);
            Undo.RecordObject(plank, "Widen the gate apron");
            FitBoards(plank, new Vector3(.14f, .012f, 1 - i * 2.35f), i * 1.3f - 1);
        }
        float[] sway = { .03f, -.05f, .06f, -.02f, .04f, -.06f }, turn = { 1.2f, -.8f, 1.6f, -1.4f, .6f, -1 };
        for (int i = 0; i < sway.Length; i++)
        {
            var plank = Place("Environment/SM_Env_Road_Planks_Straight_01", "Road plank " + i, road, Vector3.zero, 1);
            FitBoards(plank.transform, new Vector3(.14f + sway[i], .012f, 3.35f + i * 2.35f), turn[i]);
        }
        var supplies = Group("Roadside provisions", road);
        Place("Props/SM_Prop_Barrel_01", "Delivery barrel", supplies, new Vector3(-2.4f, 0, 3.15f), .82f, -17);
        Place("Props/SM_Prop_Crate_02", "Unloaded crate", supplies, new Vector3(-2.18f, 0, 4.2f), .72f, 13);
        Place("Props/SM_Prop_Crate_02", "Outer supply crate", supplies, new Vector3(-3.35f, 0, 3.55f), .95f, -9);
        // Stagger the second delivery pile to leave the shelter entrance visible.
        Place("Props/SM_Prop_Barrel_01", "Gate-side spare barrel", supplies, new Vector3(2.8f, 0, 2.95f), .70f, 34);
        Place("Props/SM_Prop_Crate_02", "Set-down road crate", supplies, new Vector3(2.15f, 0, 3.9f), .65f, -21);
        var amber = villageFire.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        RoadTorch("Provision", supplies, new Vector3(-2.9f, 0, 4.85f), .20f, amber);
        RoadTorch("Toll", supplies, new Vector3(2.92f, 0, 2.32f), .28f, amber);
        CampProp("Buildings/SM_Bld_Tent_Medium_01", "Toll shelter", supplies, new Vector3(4.8f, -.02f, -.25f), .63f, 20);
        CampProp("Props/SM_Prop_Bedroll_01", "Rolled canvas", supplies, new Vector3(2.15f, .45f, 3.9f), .64f, -12);
        CampProp("Props/SM_Prop_Crate_02", "Shelter provisions", supplies, new Vector3(3.65f, 0, 2.55f), .94f, 6);
        CampProp("Props/SM_Prop_Crate_02", "Stacked provisions", supplies, new Vector3(3.64f, .65f, 2.55f), .76f, -9);

        var fences = Group("Worn roadside fences", road);
        RoadFence("West worn fence", fences, new Vector3(-2.65f, 0, 5.25f), 84, -4);
        RoadFence("East worn fence", fences, new Vector3(2.85f, 0, 5.65f), 96, 5);

        var verge = Group("Broken verges", road);
        Place("Environment/SM_Env_Rock_02", "Hearth-side boulder", verge, new Vector3(-4.05f, -.04f, 2.8f), .60f, 37);
        Place("Environment/SM_Env_Rock_02", "East verge boulder", verge, new Vector3(3.6f, -.06f, 3.85f), .52f, -53);
        Place("Environment/SM_Env_Rock_02", "West fence stone", verge, new Vector3(-2.05f, -.04f, 5.7f), .28f, 71);
        Place("Environment/SM_Env_Rock_02", "East fence stone", verge, new Vector3(2.15f, -.03f, 6.25f), .25f, -16);
        Place("Environment/SM_Env_Rock_02", "Outer west stone", verge, new Vector3(-3.6f, -.04f, 5.85f), .38f, 112);
        // Authored pockets rather than a mirrored row or a world-sized scatter. The near-road tufts taper out behind
        // the visible foreground; their silhouettes and the fence gaps still leave the planks easy to follow.
        Vector3[] grass =
        {
            new Vector3(-1.85f, 0, 3.05f), new Vector3(-3.05f, 0, 2.8f), new Vector3(-3.6f, 0, 3.65f),
            new Vector3(-2.2f, 0, 4.7f), new Vector3(-3.3f, 0, 4.9f), new Vector3(-2.5f, 0, 6.05f),
            new Vector3(-1.95f, 0, 6.9f), new Vector3(-3.1f, 0, 7.4f), new Vector3(-2.1f, 0, 8.5f),
            new Vector3(1.85f, 0, 2.85f), new Vector3(3.1f, 0, 3.3f), new Vector3(2.85f, 0, 4.4f),
            new Vector3(3.55f, 0, 5.1f), new Vector3(1.95f, 0, 5.25f), new Vector3(2.55f, 0, 6.65f),
            new Vector3(2.0f, 0, 7.65f), new Vector3(3.25f, 0, 7.15f)
        };
        for (int i = 0; i < grass.Length; i++)
            Place("Environment/SM_Env_Grass_Preset_0" + (i % 3 == 0 ? "2" : "1"), "Verge grass " + i, verge,
                grass[i], .16f + (i % 4) * .025f, (i * 137.5f) % 360);
        // Break up the bare strip where the planks meet the grass. Keep the west shoulder
        // beside Trola open for the turn and the east shoulder clear for the walk into camp.
        Vector3[] stones =
        {
            new Vector3(1.82f, -.06f, -.9f), new Vector3(1.64f, -.05f, -.55f),
            new Vector3(1.72f, -.035f, 2.82f), new Vector3(1.62f, -.04f, 3.1f),
            new Vector3(1.55f, -.045f, 5.12f), new Vector3(1.78f, -.04f, 5.4f),
            new Vector3(-1.35f, -.05f, 2.35f), new Vector3(-1.14f, -.035f, 2.64f),
            new Vector3(-1.45f, -.05f, 4.2f), new Vector3(-1.24f, -.045f, 4.46f)
        };
        for (int i = 0; i < stones.Length; i++)
            CampProp("Environment/SM_Env_Rock_02", "Rubble " + i, verge, stones[i], i % 2 == 0 ? .19f : .11f, i * 51);
        DressGroundGrass(road);
        var watch = Group("Fireside watch", road);
        // A short windbreak with the watch colours behind the stool, silhouetted against the fire.
        CampProp("Buildings/SM_Bld_Log_Wall_02", "Watch windbreak", watch, new Vector3(-3.58f, -.03f, .32f), .58f, 61);
        var banner = CampProp("Buildings/Parts/SM_Bld_Part_Banner_04", "Watch colours", watch,
            new Vector3(-3.18f, 2.03f, .78f), .64f, 55);
        Undo.AddComponent<TrolaBannerSway>(banner).phase = 1.5f;
        var hearth = new Vector3(-1.8f, 0, .45f);
        var stand = Group("Trola at the fire", watch);
        stand.position = new Vector3(-1.11f, 0, -.16f);
        stand.LookAt(hearth);
        performer.watchPost = stand;
        performer.approachWalk = walk;
        EditorUtility.SetDirty(performer);
        CampProp("Props/SM_Prop_Camp_Fire_01", "Roadside hearth", watch, hearth, .63f);
        CampProp("Props/SM_Prop_Seat_01", "Off-duty stool", watch, new Vector3(-2.76f, 0, .95f), .82f, 32);
        CampProp("Props/SM_Prop_Pot_01", "Blackened kettle", watch, new Vector3(-2.05f, 0, 1.29f), .58f, 18);
        CampProp("Props/SM_Prop_Mug_01", "Watch mug", watch, new Vector3(-2.75f, .52f, .95f), 1, -23);
        var flame = Fire("Roadside hearth flame", watch, hearth + Vector3.up * .31f, 1.55f);
        DressFlame(flame, amber, 3.6f, 2.15f);
        flame.GetComponentInChildren<Light>().transform.position = hearth + new Vector3(-.1f, .94f, .3f);
        CampSmoke(watch, hearth + Vector3.up * .5f, -.23f);
        // Cool raking light catches the plank edges and picks out the grass between the pools of firelight.
        RoadLight("Moonlight on the road", road, new Vector3(-.7f, 5.7f, 1.8f), new Vector3(.4f, 0, 4.8f),
            RoadMoon, 36, 11, 98);
        RoadLight("Palisade skylight", road, new Vector3(2.1f, 4.6f, -.8f), new Vector3(-.2f, 1.7f, -5),
            new Color(.56f, .72f, 1), 20, 10, 115);
        RoadLight("Torch spill on deliveries", supplies, new Vector3(1.8f, 1.45f, 4.85f), new Vector3(2.9f, .5f, 3.2f),
            new Color(1, .64f, .32f), 3.8f, 3.8f, 105);
        RoadLight("Hearth spill on windbreak", watch, new Vector3(-1.6f, 1.12f, 1.2f), banner.transform.position - Vector3.up,
            new Color(1, .57f, .24f), 1.15f, 3.5f, 85);
        RoadLight("Reflected firelight", watch, new Vector3(-1.33f, 1.28f, 1.65f), stand.position + Vector3.up * 1.42f,
            new Color(1, .69f, .4f), 5.4f, 2.8f, 72);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        Debug.Log("[Village Gate] Road, toll shelter, fireside watch and Trola's approach marks saved.");
    }

    private static void RoadLight(string name, Transform parent, Vector3 from, Vector3 to, Color color,
        float intensity, float range, float angle)
    {
        var lamp = Group(name, parent);
        lamp.position = from;
        lamp.LookAt(to);
        var light = lamp.gameObject.AddComponent<Light>();
        light.type = LightType.Spot; light.color = color;
        light.spotAngle = angle; light.innerSpotAngle = angle * .62f; light.intensity = intensity; light.range = range;
        // Keep the four portrait shadow maps at full resolution in the existing atlas.
        light.shadows = LightShadows.None;
    }

    private static void FitBoards(Transform plank, Vector3 at, float yaw)
    {
        plank.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        plank.localScale = new Vector3(.94f, .55f, 1.10f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(plank);
    }

    private static void RoadTorch(string name, Transform parent, Vector3 at, float scale, Material amber)
    {
        CampProp("Props/SM_Prop_Torch_01", name + " torch", parent, at, scale, -8);
        var flame = Fire(name + " torch flame", parent, at + Vector3.up * (5.95f * scale), scale * 3.25f);
        DressFlame(flame, amber, 4.2f, 3.2f);
    }

    private static void DressFlame(GameObject flame, Material amber, float intensity, float range)
    {
        var particles = flame.GetComponent<ParticleSystem>();
        var main = particles.main;
        main.startColor = new Color(1, .64f, .36f);
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(.045f, .12f);
        main.startSizeY = new ParticleSystem.MinMaxCurve(.14f, .33f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.32f, .75f);
        var shape = particles.shape;
        shape.radius = .075f;
        var emission = particles.emission;
        emission.rateOverTime = 58;
        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = -.065f; velocity.y = .14f; velocity.z = 0;
        flame.GetComponent<ParticleSystemRenderer>().sharedMaterial = amber;
        var light = flame.GetComponentInChildren<Light>();
        light.color = new Color(1, .59f, .26f); light.intensity = intensity; light.range = range;
    }

    [MenuItem("Xybrid/Avatar Demo/Build Road Grass")]
    public static void BuildRoadGrass()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before dressing the ground.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != Demo + "/GoblinSpeakingDemo.unity") throw new InvalidOperationException("Open GoblinSpeakingDemo first.");
        var set = GameObject.Find("Village Gate Set");
        var road = set != null ? set.transform.Find("Road approach") : null;
        if (road == null) throw new InvalidOperationException("Build the road approach first.");
        for (int i = 1; i <= 2; i++)
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Pack + "Environment/SM_Env_Grass_Preset_0" + i + ".prefab") == null)
                throw new InvalidOperationException("Finish importing Goblin War Camp grass.");
        converted.Clear();
        Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName("Dress road ground with grass");
        var old = road.Find("Ground grass");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        DressGroundGrass(road);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        Debug.Log("[Village Gate] Low grass beds saved across the visible gate apron.");
    }

    private static void DressGroundGrass(Transform road)
    {
        var ground = Group("Ground grass", road);
        // Broad, short overlapping beds cover the exposed soil; the taller verge pockets remain for silhouettes.
        // Only the visible apron is planted. The outer row stops early as the distant view narrows towards us.
        for (int side = -1; side <= 1; side += 2)
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < (row == 0 ? 7 : 4); i++)
                {
                    float z = -3.8f + i * 1.75f + .15f * Mathf.Sin(i * 2.4f + side + row);
                    float spread = .34f + (i % 3) * .025f + row * .035f;
                    var patch = Place("Environment/SM_Env_Grass_Preset_0" + ((i + row) % 2 + 1),
                        "Low grass " + side + "-" + row + "-" + i, ground, new Vector3(0, -.015f, z), spread,
                        (i * 137.5f + row * 51 + side * 23) % 360);
                    patch.transform.localScale = new Vector3(spread, .10f + (i % 3) * .015f, spread);
                    bool any = false; var bounds = new Bounds();
                    foreach (var renderer in patch.GetComponentsInChildren<Renderer>())
                    {
                        if (!renderer.enabled) continue;
                        if (!any) { bounds = renderer.bounds; any = true; } else bounds.Encapsulate(renderer.bounds);
                    }
                    // Align the actual mesh edge, after rotation, to the road shoulder. The prefab's off-centre pivot
                    // and wide footprint must not put grass across the planks or Trola's feet.
                    float edge = (side < 0 ? -.9f : 1.3f) + side * (row * 2.1f + .10f * Mathf.Sin(i * 1.7f));
                    if (any) patch.transform.position += Vector3.right * (edge - (side < 0 ? bounds.max.x : bounds.min.x));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(patch.transform);
                }
    }

    private static void RoadFence(string name, Transform parent, Vector3 position, float yaw, float lean)
    {
        var go = Place("Buildings/SM_Bld_Log_Wall_02", name, parent, position, .28f, yaw);
        // Reuse the camp's uneven logs as low, leaning road-edge remnants, not full-height fortifications.
        go.transform.localScale = new Vector3(.28f, .13f, .28f);
        go.transform.rotation = Quaternion.Euler(0, yaw, lean);
        bool any = false; var bounds = new Bounds();
        foreach (var renderer in go.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled) continue;
            if (!any) { bounds = renderer.bounds; any = true; } else bounds.Encapsulate(renderer.bounds);
        }
        if (any) go.transform.position += Vector3.up * (position.y - bounds.min.y - .025f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
    }

    private static Transform Group(string name, Transform parent)
    {
        var group = new GameObject(name); Undo.RegisterCreatedObjectUndo(group, "Create village group");
        group.transform.SetParent(parent, false); return group.transform;
    }

    private static GameObject Place(string relative, string name, Transform parent, Vector3 position, float scale, float yaw = 0)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Pack + relative + ".prefab");
        if (prefab == null) throw new InvalidOperationException("Missing village piece: " + relative);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Place " + name); go.name = name;
        go.transform.SetParent(parent, false); go.transform.position = position;
        go.transform.localScale = Vector3.one * scale; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
        PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
        {
            Undo.RecordObject(renderer, "Use village URP material");
            if (renderer.name.EndsWith("_Shadow", StringComparison.Ordinal))
            {
                renderer.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(renderer); continue;
            }
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++) if (materials[i] != null) materials[i] = LitMaterial(materials[i]);
            renderer.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        return go;
    }

    private static string LitMaterialPath(Material source)
    {
        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
        return Materials + "/" + source.name + "-" + guid.Substring(0, 8) + ".mat";
    }

    private static Material LitMaterial(Material source)
    {
        if (converted.TryGetValue(source, out var existing)) return existing;
        string path = LitMaterialPath(source);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        Undo.RecordObject(mat, "Set scene palette material");
        string map = source.HasProperty("_Albedo_Map") ? "_Albedo_Map" : source.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
        Texture texture = source.HasProperty(map) ? source.GetTexture(map) : null;
        Color tint = Color.white;
        foreach (string key in new[] { "_Albedo_Tint", "_Albedo_Color", "_BaseColor", "_Color" })
            if (source.HasProperty(key)) { tint = source.GetColor(key); break; }
        mat.SetTexture("_BaseMap", texture); mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Smoothness", .05f); mat.SetFloat("_Metallic", 0);
        if (source.HasProperty(map))
        {
            mat.SetTextureScale("_BaseMap", source.GetTextureScale(map)); mat.SetTextureOffset("_BaseMap", source.GetTextureOffset(map));
        }
        if (source.HasProperty("_Normal_Map") && source.GetTexture("_Normal_Map") != null)
        {
            mat.SetTexture("_BumpMap", source.GetTexture("_Normal_Map")); mat.EnableKeyword("_NORMALMAP");
        }
        if (source.IsKeywordEnabled("_ALPHATEST_ON") || source.name.IndexOf("Grass", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            mat.SetFloat("_AlphaClip", 1); mat.SetFloat("_Cutoff", .4f); mat.EnableKeyword("_ALPHATEST_ON");
        }
        if (source.name.IndexOf("Grass", StringComparison.OrdinalIgnoreCase) >= 0) mat.SetFloat("_Cull", 0);
        if (source.name.StartsWith("Banner", StringComparison.Ordinal)) mat.SetFloat("_Cull", 0);
        converted[source] = mat; EditorUtility.SetDirty(mat); return mat;
    }

    private static Material SolidMaterial(string name, Color color)
    {
        string path = Materials + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.SetColor("_BaseColor", color); mat.SetFloat("_Smoothness", 0); EditorUtility.SetDirty(mat); return mat;
    }

    private static Material Sky()
    {
        string path = Materials + "/VillageSky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (sky == null) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, path); }
        sky.SetColor("_SkyTint", new Color(.52f, .60f, .69f));
        sky.SetColor("_GroundColor", new Color(.31f, .33f, .27f));
        sky.SetFloat("_AtmosphereThickness", 1.15f); sky.SetFloat("_Exposure", .85f); sky.SetFloat("_SunSize", .025f);
        EditorUtility.SetDirty(sky); return sky;
    }

    private static void ConfigureLight(string name, Color color, float intensity, Vector3 angles)
    {
        var go = GameObject.Find(name); if (go == null) return;
        var light = go.GetComponent<Light>(); if (light == null) return;
        Undo.RecordObject(light, "Set outdoor lighting"); Undo.RecordObject(go.transform, "Set outdoor lighting");
        light.color = color; light.intensity = intensity; go.transform.rotation = Quaternion.Euler(angles);
        light.shadows = name == "Key" ? LightShadows.Soft : LightShadows.None;
        if (name == "Key") RenderSettings.sun = light;
    }

    private static GameObject Fire(string name, Transform parent, Vector3 position, float scale, bool lamp = true)
    {
        var go = new GameObject(name); Undo.RegisterCreatedObjectUndo(go, "Create torch flame");
        go.transform.SetParent(parent, false); go.transform.position = position; go.transform.localScale = Vector3.one * scale;
        var particles = go.AddComponent<ParticleSystem>(); particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main; main.duration = 1; main.loop = true; main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.30f, .65f); main.startSpeed = new ParticleSystem.MinMaxCurve(.25f, .55f);
        main.startSize = new ParticleSystem.MinMaxCurve(.11f, .22f); main.maxParticles = 64; main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startColor = new Color(1, .63f, .16f, .85f);
        var emission = particles.emission; emission.rateOverTime = 28;
        var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 8; shape.radius = .08f;
        go.transform.rotation = Quaternion.Euler(-90, 0, 0);
        var color = particles.colorOverLifetime; color.enabled = true;
        var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(new Color(1, .90f, .40f), 0), new GradientColorKey(new Color(1, .30f, .04f), .6f), new GradientColorKey(new Color(.4f, .06f, .01f), 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.9f, .15f), new GradientAlphaKey(0, 1) }); color.color = gradient;
        var size = particles.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .4f), new Keyframe(.25f, 1), new Keyframe(1, 0)));
        var renderer = go.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = FlameMaterial(); renderer.renderMode = ParticleSystemRenderMode.Billboard;
        if (lamp)
        {
            var bulb = new GameObject("Warm torch light"); Undo.RegisterCreatedObjectUndo(bulb, "Create torch light"); bulb.transform.SetParent(go.transform, false);
            var light = bulb.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1, .40f, .10f); light.intensity = 2; light.range = 3.5f;
        }
        particles.Play();
        return go;
    }

    private static Material FlameMaterial()
    {
        string path = Materials + "/Flame.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path); if (mat != null) return mat;
        var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
        {
            float radius = new Vector2((x - 15.5f) / 15.5f, (y - 15.5f) / 15.5f).magnitude;
            texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1 - radius) * 2)));
        }
        texture.Apply(); AssetDatabase.CreateAsset(texture, Materials + "/FlameMask.asset");
        mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); mat.SetTexture("_BaseMap", texture);
        mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0); mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000;
        AssetDatabase.CreateAsset(mat, path); return mat;
    }

    private static void EnsureFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
        {
            int slash = path.LastIndexOf('/'); AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
