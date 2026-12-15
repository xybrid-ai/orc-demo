using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class XybridVillageGateScene
{
    private static readonly Color RoadMoon = new Color(.83f, .87f, .96f);
    private const string MarshTorch = "Props/SM_Prop_Torch_01";
    private const string MarshTree = "Environment/SM_Env_Tree_Marsh_02";
    private const string MarshRock = "Environment/SM_Env_Rock_02";
    private const string MarshGrass = "Environment/SM_Env_Grass_Preset_0";

    [MenuItem("Xybrid/Avatar Demo/Build Marsh Environment")]
    public static void BuildMarshEnvironment()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != Demo + "/GoblinSpeakingDemo.unity") throw new InvalidOperationException("Open GoblinSpeakingDemo first.");
        var set = GameObject.Find("Village Gate Set")?.transform;
        var earth = set?.Find("Approach and ground/Surrounding earth");
        var dirt = set?.Find("Approach and ground/Worn gate approach");
        var moon = set?.Find("Road approach/Moonlight on the road")?.GetComponent<Light>();
        if (!earth || !dirt || !moon || !RenderSettings.skybox || !set.Find("Camp activity"))
            throw new InvalidOperationException("Build the dusk camp, road and camp activity first.");

        // Resolve the same local dependencies as the original set before replacing any dressing.
        T Require<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset) throw new InvalidOperationException("Missing marsh dependency: " + path);
            return asset;
        }
        // Use the existing converted palette without rewriting the shared camp materials.
        converted.Clear();
        foreach (string piece in new[] { MarshTree, MarshRock, MarshGrass + 1, MarshGrass + 2, MarshTorch })
        {
            var prefab = Require<GameObject>(Pack + piece + ".prefab");
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var source in renderer.sharedMaterials)
                    if (source && !converted.ContainsKey(source))
                        converted[source] = Require<Material>(LitMaterialPath(source));
        }
        var tile = Require<GameObject>(Pack + "Environment/SM_Env_Ground_Dirt_Flat_01.prefab");
        var mud = Require<Material>(LitMaterialPath(tile.GetComponent<Renderer>().sharedMaterial));
        var soilShader = Require<Shader>(Demo + "/Shaders/MarshSoil.shader");
        var woodShader = Require<Shader>(Demo + "/Shaders/MarshWoodland.shader");
        var mistShader = Require<Shader>(Demo + "/Shaders/MarshMist.shader");
        var glint = Require<Material>(Demo + "/Materials/Dusk/Amber torch flame.mat");
        if (!mud.GetTexture("_BaseMap") || !mud.GetTexture("_BumpMap"))
            throw new InvalidOperationException("Restore the camp mud and normal maps first.");

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Dress the marsh");
        var old = set.Find("Marsh environment");
        if (old) Undo.DestroyObjectImmediate(old.gameObject);
        var marsh = Group("Marsh environment", set);
        XybridDuskScene.ApplySky();
        Undo.RecordObject(moon, "Neutral road moonlight");
        moon.color = RoadMoon;
        DressSoil(earth, dirt, MarshMaterial("Marsh soil", soilShader), mud);
        var wood = MarshMaterial("Marsh woodland", woodShader);
        Woodland(Group("Woodland", marsh), wood);
        var grass = Group("Sedge", marsh);
        Banks(Group("Banks", marsh), grass, wood);
        MarshLight(marsh);
        var air = Undo.AddComponent<MarshAir>(marsh.gameObject);
        air.sedge = grass;
        var fires = Group("Outer watch", marsh);
        CampProp(MarshTorch, "Hollow torch", fires, new Vector3(10, -.1f, -8.3f), .42f);
        CampProp(MarshTorch, "Far torch", fires, new Vector3(9.2f, 1.1f, -11.9f), .416f);
        CampProp(MarshTorch, "Ridge torch", fires, new Vector3(-10.2f, -.1f, -6.8f), .4f);
        CampProp(MarshTorch, "Palisade torch", fires, new Vector3(-8.2f, 1.4f, -15), .35f);
        air.torches = fires;
        air.mist = MarshMaterial("Marsh mist", mistShader);
        air.glint = glint;
        EditorUtility.SetDirty(air);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Marsh] Saved the marsh banks, moonlit woods and the worn approach.");
    }

    private static Material MarshMaterial(string name, Shader shader)
    {
        string path = Materials + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
        return material;
    }

    private static void DressSoil(Transform earth, Transform dirt, Material soil, Material mud)
    {
        Undo.RecordObject(soil, "Set marsh textures");
        soil.SetTexture("_BaseMap", mud.GetTexture("_BaseMap"));
        soil.SetTexture("_BumpMap", mud.GetTexture("_BumpMap"));
        EditorUtility.SetDirty(soil);
        foreach (var surface in new[] { earth, dirt })
        {
            var renderer = surface.GetComponent<Renderer>();
            Undo.RecordObject(renderer, "Dress the soil");
            renderer.sharedMaterial = soil;
            if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        // The five-metre tile pivots at the front corner. Keep the camp end at -10 and reach
        // just past the last plank at +16.23. The low relief meets the bottoms of the boards.
        Undo.RecordObject(dirt, "Extend the worn soil");
        dirt.position = new Vector3(7.5f, -.009f, 16.5f);
        dirt.localScale = new Vector3(3, .15f, 5.3f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(dirt);
    }

    private static void Silhouette(Transform piece, Material wood)
    {
        var renderer = piece.GetComponent<Renderer>();
        renderer.sharedMaterial = wood;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
    }

    private static void Woodland(Transform parent, Material wood)
    {
        void Tree(float x, float z, float width, float height, float yaw)
        {
            var tree = CampProp(MarshTree, "Alder " + parent.childCount, parent,
                new Vector3(x, -.18f, z), width, yaw).transform;
            if (z < -6) Silhouette(tree, wood);
            tree.localScale = new Vector3(width, height, width);
            PrefabUtility.RecordPrefabInstancePropertyModifications(tree);
        }

        // Uneven stands on the two flanks leave windows onto the water and the fires behind the walls.
        // Positive X is screen left. Leave an opening above the original left tree for the moon.
        Tree(8.35f, 2.4f, .47f, .69f, 105);
        Tree(10.2f, -4.8f, .43f, .58f, 48);
        Tree(8.4f, -8.8f, .3f, .42f, 221);
        Tree(-7.55f, 4.5f, .43f, .76f, 52);
        Tree(-9.6f, -1.8f, .6f, .91f, 187);
        Tree(-8.7f, -8.5f, .36f, .46f, -72);
        Tree(-6.9f, -13, .33f, .54f, 84);

        var rng = new System.Random(437);
        float Next() => (float)rng.NextDouble();
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 6; i++)
                Tree(side * (9.7f + 7 * Next()), -10 - i * 2.1f, .35f + .28f * Next(), .41f + .39f * Next(), 360 * Next());
            for (int i = 0; i < 12; i++)
            {
                float x = 3.5f + i * 1.85f + Next(), z = -26 - 13 * Next();
                float canopy = Mathf.Lerp(.47f, .86f, Mathf.InverseLerp(4, 20, x));
                Tree(side * x, z, .28f + .38f * Next(), canopy * (.62f + .5f * Next()), 360 * Next());
            }
        }
    }

    private static void Banks(Transform bank, Transform grass, Material wood)
    {
        var rng = new System.Random(571);
        float Next() => (float)rng.NextDouble();
        void Stone(float x, float z, float width, float height)
        {
            var rock = CampProp(MarshRock, "Bank stone " + bank.childCount, bank,
                new Vector3(x, -height * .32f, z), width, 360 * Next()).transform;
            if (z < -6) Silhouette(rock, wood);
            rock.localScale = new Vector3(width, height, width * (.68f + Next() * .5f));
            PrefabUtility.RecordPrefabInstancePropertyModifications(rock);
        }
        void Sedge(float x, float z, float radius, float height)
        {
            var tuft = Place(MarshGrass + (1 + grass.childCount % 2), "Rushes " + grass.childCount, grass,
                new Vector3(x, -.05f, z), radius, 360 * Next()).transform;
            tuft.localScale = new Vector3(radius, height, radius);
            PrefabUtility.RecordPrefabInstancePropertyModifications(tuft);
        }

        for (int side = -1; side <= 1; side += 2)
        {
            // Low shelves hide the level edge of the distant ground plane beyond each wall end.
            for (int i = 0; i < 5; i++)
                Stone(side * (8 + i * 3), -13 - Next() * 5, 4 + Next() * 3, 1.8f + Next() * 2.2f);
            for (int i = 0; i < 11; i++)
            {
                float z = -5 + i * 1.54f + Next();
                float x = side * (7.1f - i * .32f + Next() * 1.2f);
                Stone(x, z, .46f + Next() * 1.02f, .15f + Next() * .79f);
                Sedge(x - side * .6f, z + .57f, .48f + Next() * .17f, .24f + Next() * .32f);
            }
            for (int i = 0; i < 6; i++)
            {
                float z = 6.9f + i + Next();
                float x = side * (2.35f + Next() * .83f);
                Sedge(x, z, .22f + Next() * .09f, .1f + Next() * .19f);
                Stone(x, z + .31f, .22f + Next() * .5f, .12f + Next() * .35f);
            }
            // Buried fragments hug the boards, outside the fireside turn and the entry path.
            for (int i = 0; i < 14; i++)
                Stone(.14f + side * (1.04f + Next() * .44f), 2.6f + Next() * 8.7f,
                    .046f + Next() * .13f, .046f + Next() * .08f);
        }
        // Close the gaps between the ends of the wall and the two trunks at the frame edges.
        Stone(8.8f, -2.9f, 1.25f, 1.18f);
        Stone(9.85f, -3.95f, 1.3f, .74f);
        Stone(-8.5f, -3.5f, 1.36f, .83f);
        Stone(-9.2f, -4.2f, .94f, 1.43f);
        Sedge(8.65f, -2.1f, .51f, .57f);
        Sedge(-8.7f, -2.5f, .59f, .52f);
        Sedge(6.15f, .9f, .39f, .51f);
        Sedge(-6.12f, 2.4f, .37f, .47f);
    }

    private static void MarshLight(Transform parent)
    {
        // No new shadow maps. Rake the verge and two watch platforms without lighting the portrait.
        for (int side = -1; side <= 1; side += 2)
        {
            RoadLight("Watch reflection " + side, parent, new Vector3(side * 4.5f, 3.7f, -4.8f),
                new Vector3(side * 4.1f, 3, -6), new Color(1, .72f, .44f), 2.7f, 2.45f, 63);
            RoadLight("Last firelight " + side, parent, new Vector3(side * 9.64f, 2.3f, -6.38f),
                new Vector3(side * 8.85f, .1f, -3.1f), new Color(1, .53f, .18f), 7, 6, 104);
            RoadLight("Silver bank " + side, parent, new Vector3(side * 5, 5, 3),
                new Vector3(side * 5, 0, 6.8f), new Color(.91f, .92f, .91f), 18, 7.5f, 84);
        }
        RoadLight("Torch on the mud", parent, new Vector3(2.4f, 1.23f, 2.9f),
            new Vector3(1.27f, 0, 4.5f), new Color(1, .62f, .29f), 3, 3.85f, 85);
        RoadLight("Coals on the mud", parent, new Vector3(-1.78f, .5f, .65f),
            new Vector3(-1.12f, 0, 1.43f), new Color(1, .54f, .21f), 1.75f, 2.3f, 118);
    }
}
