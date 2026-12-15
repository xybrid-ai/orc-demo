using System;
using UnityEngine;
using UnityEngine.UI;

// The interface skin (docs/interface.md): Synty INTERFACE Dark Fantasy HUD frames and bars dressed over the uGUI the
// view and the experience director build in code. Layout, Text components, names and the subtitle's text are theirs and
// never change; this only adds sprites behind and around them. The pack is a local, optional dependency staged by
// tools/setup_synty_hud.py: Current is null without it (or with -xybridNoSkin), and callers then run as before.
// Every helper is idempotent, never throws (a warning instead), creates objects only in Play mode, and puts them on
// the UI layer with raycastTarget off.
public sealed class GatekeeperSkin : ScriptableObject
{
    public const string NoSkinFlag = "-xybridNoSkin", ResourceName = "GatekeeperSkin";

    [Header("Sprites (written by Xybrid > Avatar Demo > Build Interface Skin)")]
    [Tooltip("SPR_DarkFantasy_Frame_Box_Medium_12: the spiked frame around answer buttons, Start and Try again.")]
    public Sprite frame;
    [Tooltip("SPR_DarkFantasy_Frame_Box_Medium_01_Background: every skinned button's fill, tinted by the button's colour.")]
    public Sprite fill;
    [Tooltip("SPR_DarkFantasy_Bar_04_Left and _Right: the outcome banner's top bar, two halves meeting at the centre.")]
    public Sprite barLeft, barRight;
    [Tooltip("SPR_DarkFantasy_Bar_13: the outcome banner's bottom bar.")]
    public Sprite barBottom;
    [Tooltip("SPR_HUD_DarkFantasy_Bar_Parchment_01: the speaker plate, ACCESS DENIED's reason bar and the optional subtitle bar.")]
    public Sprite parchment;

    [Header("Buttons")]
    [Tooltip("The frame's tint (the sprite is pale steel).")]
    public Color frameTint = new Color(.74f, .74f, .74f, 1);
    [Tooltip("The fill's smallest pixels-per-unit multiplier: higher keeps its shaded rim narrower.")]
    public float fillMultiplier = 4.4f;

    [Header("Outcome banner (ACCESS GRANTED, ACCESS DENIED, THROWN OUT)")]
    public Color bandColor = new Color(4 / 255f, 8 / 255f, 13 / 255f, .94f);
    [Tooltip("The dark band behind the lettering, in canvas units (1920 x 1080), and the share of its width that fades at either end.")]
    public Vector2 bandSize = new Vector2(1400, 150);
    [Range(0, .5f)] public float bandFade = .13f;
    [Tooltip("Width of each half of the top bar and of the bottom bar, and the bars' drawn height, in canvas units.")]
    public float topBarHalfWidth = 450, bottomBarWidth = 850, barHeight = 64;
    public Color barTint = Color.white;

    [Header("Subtitle bar and speaker plate")]
    [Tooltip("Draw the parchment bar behind Trola's subtitle. Off by default: the dialogue shade gives the line its contrast.")]
    public bool subtitleBar;
    public Color subtitleBarColor = new Color(31 / 255f, 43 / 255f, 46 / 255f, .6f);
    [Tooltip("Space around Trola's subtitle inside its bar, and the bar's smallest height, in canvas units.")]
    public Vector2 subtitlePadding = new Vector2(64, 12);
    public float subtitleMinHeight = 60;
    [Tooltip("The parchment's pixels-per-unit multiplier: its torn left edge is 300 sprite pixels.")]
    public float parchmentMultiplier = 4;
    public string speakerName = "Gatekeeper";
    public Color plateColor = new Color(31 / 255f, 43 / 255f, 46 / 255f, .6f), speakerColor = new Color(.56f, .77f, .86f);
    public Vector2 plateSize = new Vector2(220, 44);
    [Tooltip("The plate's shift from the subtitle's left edge, in canvas units (positive moves it right).")]
    public float plateInset;
    public int speakerFontSize = 28;
    [Tooltip("Gap between the plate and the subtitle's top (the bar's, when it is on), and between the plate and the player's line above it.")]
    public float plateGap = 4, playerLineGap = 6;

    [Header("ACCESS DENIED's reason")]
    public Color reasonBarColor = new Color(8 / 255f, 11 / 255f, 13 / 255f, .9f);
    public Vector2 reasonPadding = new Vector2(70, 12);

    // Frame_Box_Medium_12 is 512 pixels square with 250-pixel borders; its line runs about 52 pixels in from the top and
    // bottom and 62 from the sides. uGUI shrinks sliced borders that do not fit, per axis, which squashes the corners on
    // short buttons, so the frame's multiplier and its overhang both follow the button's height: 396 / height keeps the
    // borders exactly fitting a frame that overhangs by 52 / multiplier, which puts the line on the fill's edge.
    private const float FrameFit = 396, FrameLineY = 52, FrameLineX = 62, FillBorder = 130, BarPixels = 128;

    private static GatekeeperSkin current;
    private static bool loaded;
    private static Texture2D bandTexture;
    private static TextGenerator measure;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() { current = null; loaded = false; }

    // The skin, or null when it is not built, any sprite is missing (the pack is not staged) or -xybridNoSkin is passed.
    public static GatekeeperSkin Current
    {
        get
        {
            if (loaded) return current;
            loaded = true;
            try
            {
                if (Array.IndexOf(Environment.GetCommandLineArgs(), NoSkinFlag) >= 0) return current = null;
                var skin = Resources.Load<GatekeeperSkin>(ResourceName);
                current = skin != null && skin.Complete ? skin : null;
            }
            catch (Exception error) { Debug.LogWarning("[Interface] Skin unavailable: " + error.Message); current = null; }
            return current;
        }
    }
    public bool Complete => frame != null && fill != null && barLeft != null && barRight != null && barBottom != null && parchment != null;
    // F4 and the session dump.
    public static string Describe() => Current != null ? "Interface skin: Synty Dark Fantasy frames (docs/interface.md)"
        : Array.IndexOf(Environment.GetCommandLineArgs(), NoSkinFlag) >= 0 ? "Interface skin: off (" + NoSkinFlag + ")"
        : "Interface skin: plain (pack not staged; tools/setup_synty_hud.py)";

    // ---------------------------------------------------------------- Buttons
    // The fill on the button's own target graphic (its colour writes and hover tint keep multiplying as before) and,
    // when framed, a "Frame" child behind the label. Sets both states: copies of a dressed button inherit its frame.
    public void Dress(Button button, bool framed, float height)
    {
        if (!Application.isPlaying || button == null) return;
        try
        {
            height = Mathf.Max(8, height);
            var image = button.targetGraphic as Image;
            if (image != null)
            {
                image.sprite = fill; image.type = Image.Type.Sliced; image.fillCenter = true;
                image.pixelsPerUnitMultiplier = Mathf.Max(fillMultiplier, 2 * FillBorder / height);
            }
            var edge = button.transform.Find("Frame") as RectTransform;
            if (!framed) { if (edge != null && edge.gameObject.activeSelf) edge.gameObject.SetActive(false); return; }
            Image line;
            if (edge == null)
            {
                line = Make<Image>("Frame", button.transform, button.gameObject.layer);
                edge = line.rectTransform;
                edge.SetSiblingIndex(0); // Behind the label.
            }
            else line = edge.GetComponent<Image>();
            if (!edge.gameObject.activeSelf) edge.gameObject.SetActive(true);
            float multiplier = FrameFit / height;
            line.sprite = frame; line.type = Image.Type.Sliced; line.fillCenter = false; line.color = frameTint;
            line.pixelsPerUnitMultiplier = multiplier;
            edge.anchorMin = Vector2.zero; edge.anchorMax = Vector2.one; edge.pivot = new Vector2(.5f, .5f);
            var overhang = new Vector2(FrameLineX, FrameLineY) / multiplier;
            edge.offsetMin = -overhang; edge.offsetMax = overhang;
        }
        catch (Exception error) { Debug.LogWarning("[Interface] Could not dress " + button.name + ": " + error.Message); }
    }

    // ---------------------------------------------------------------- Outcome banner
    // A dark band fading at either end, the top bar in two halves meeting at the centre and the bottom bar, centred on a
    // root the caller places with PlaceBanner wherever it places the lettering. Built behind whatever is added after it.
    public RectTransform Banner(Transform parent)
    {
        if (!Application.isPlaying || parent == null) return null;
        try
        {
            var root = Make<RectTransform>("Banner", parent, parent.gameObject.layer, false);
            root.sizeDelta = bandSize;
            var band = Make<RawImage>("Band", root, root.gameObject.layer);
            band.texture = BandTexture(); band.color = bandColor;
            Stretch(band.rectTransform);
            float multiplier = BarPixels / Mathf.Max(1, barHeight); // The bars have no vertical border.
            Bar(root, "Top left", barLeft, multiplier, new Vector2(-topBarHalfWidth, bandSize.y / 2), topBarHalfWidth);
            Bar(root, "Top right", barRight, multiplier, new Vector2(0, bandSize.y / 2), topBarHalfWidth);
            Bar(root, "Bottom", barBottom, multiplier, new Vector2(-bottomBarWidth / 2, -bandSize.y / 2), bottomBarWidth);
            return root;
        }
        catch (Exception error) { Debug.LogWarning("[Interface] Could not build the banner: " + error.Message); return null; }
    }
    public static void PlaceBanner(RectTransform banner, float height)
    {
        if (banner == null) return;
        banner.anchorMin = banner.anchorMax = new Vector2(.5f, height); banner.pivot = new Vector2(.5f, .5f);
        banner.anchoredPosition = Vector2.zero;
    }
    private void Bar(RectTransform root, string name, Sprite sprite, float multiplier, Vector2 left, float width)
    {
        var bar = Make<Image>(name, root, root.gameObject.layer);
        bar.sprite = sprite; bar.type = Image.Type.Sliced; bar.fillCenter = true; bar.color = barTint;
        bar.pixelsPerUnitMultiplier = multiplier;
        var rect = bar.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.pivot = new Vector2(0, .5f);
        rect.anchoredPosition = left; rect.sizeDelta = new Vector2(width, barHeight);
    }
    private Texture2D BandTexture()
    {
        if (bandTexture != null) return bandTexture;
        const int width = 128;
        bandTexture = new Texture2D(width, 1, TextureFormat.RGBA32, false) { name = "Banner band (runtime)", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        for (int x = 0; x < width; x++)
        {
            float edge = Mathf.Clamp01(Mathf.Min(x, width - 1 - x) / (width * Mathf.Max(.01f, bandFade)));
            bandTexture.SetPixel(x, 0, new Color(1, 1, 1, edge * edge * (3 - 2 * edge)));
        }
        bandTexture.Apply(false, true);
        return bandTexture;
    }

    // ---------------------------------------------------------------- Parchment plates
    // A parchment bar to sit behind a line of text: built inactive as a sibling just before `before` (so it draws behind
    // it), or as the last child of `parent` without one. SizePlate shows and fits it.
    public Image Plate(Transform parent, string name, Color color, Transform before = null)
    {
        if (!Application.isPlaying || parent == null) return null;
        try
        {
            var plate = Make<Image>(name, parent, before != null ? before.gameObject.layer : parent.gameObject.layer);
            plate.sprite = parchment; plate.type = Image.Type.Sliced; plate.fillCenter = true; plate.color = color;
            plate.pixelsPerUnitMultiplier = parchmentMultiplier;
            plate.rectTransform.anchorMin = plate.rectTransform.anchorMax = new Vector2(.5f, .5f);
            if (before != null && before.parent == parent) plate.transform.SetSiblingIndex(before.GetSiblingIndex());
            plate.gameObject.SetActive(false);
            return plate;
        }
        catch (Exception error) { Debug.LogWarning("[Interface] Could not build " + name + ": " + error.Message); return null; }
    }

    // Fits `plate` (a sibling of `text`) around `plain` as `text` would lay it out, centred on the text's rect: the widest
    // line plus padding, the lines' height plus padding (at least minHeight). Measured with a private generator, so the
    // Text and its layout caches are never touched. Anchored where the text is anchored, so it holds at any screen size.
    // Hidden for an empty line. Returns the plate's rect relative to that anchor (zero when hidden); Follow places
    // another plate in the same space.
    public static Rect SizePlate(Image plate, Text text, string plain, Vector2 padding, float minHeight)
    {
        var size = Vector2.zero;
        bool show = text != null && !string.IsNullOrWhiteSpace(plain);
        try { if (show) size = Measure(text, plain); }
        catch (Exception error) { Debug.LogWarning("[Interface] Could not measure " + text.name + ": " + error.Message); show = false; }
        return SizePlate(plate, text, show, size, padding, minHeight);
    }
    // The same with the line's laid-out size already measured (Measure), for a caller that fits every frame.
    public static Rect SizePlate(Image plate, Text text, bool show, Vector2 size, Vector2 padding, float minHeight)
    {
        if (plate == null || text == null) return default;
        try
        {
            show &= text.isActiveAndEnabled;
            if (plate.gameObject.activeSelf != show) plate.gameObject.SetActive(show);
            if (!show) return default;
            var rect = text.rectTransform;
            // anchoredPosition is the pivot's offset from this point of the anchors.
            var anchor = rect.anchorMin + Vector2.Scale(rect.anchorMax - rect.anchorMin, rect.pivot);
            Vector2 centre = rect.anchoredPosition + rect.rect.center;
            var box = new Vector2(Mathf.Min(size.x, rect.rect.width) + 2 * padding.x, Mathf.Max(minHeight, size.y + 2 * padding.y));
            Follow(plate, anchor, centre, box);
            return new Rect(centre - box / 2, box);
        }
        catch (Exception error) { Debug.LogWarning("[Interface] Could not fit " + plate.name + ": " + error.Message); return default; }
    }
    public static void Follow(Image plate, Vector2 anchor, Vector2 centre, Vector2 size)
    {
        var target = plate.rectTransform;
        if (target.anchorMin != anchor || target.anchorMax != anchor) { target.anchorMin = target.anchorMax = anchor; }
        if (target.pivot != new Vector2(.5f, .5f)) target.pivot = new Vector2(.5f, .5f);
        if (target.sizeDelta != size) target.sizeDelta = size;
        if (target.anchoredPosition != centre) target.anchoredPosition = centre;
    }
    // The laid-out size of `plain` in `text`'s rect, in canvas units: the widest wrapped line and the lines' height.
    public static Vector2 Measure(Text text, string plain)
    {
        measure ??= new TextGenerator();
        var bounds = text.rectTransform.rect.size;
        var settings = text.GetGenerationSettings(bounds);
        settings.richText = false;
        float scale = Mathf.Max(.0001f, text.pixelsPerUnit);
        measure.Populate(plain, settings);
        var lines = measure.GetLinesArray(); // A copy: the generator is reused below.
        float height = measure.GetPreferredHeight(plain, settings) / scale;
        var single = settings; single.horizontalOverflow = HorizontalWrapMode.Overflow;
        float widest = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int start = Mathf.Clamp(lines[i].startCharIdx, 0, plain.Length);
            int end = i + 1 < lines.Length ? Mathf.Clamp(lines[i + 1].startCharIdx, start, plain.Length) : plain.Length;
            string part = plain.Substring(start, end - start).Trim();
            if (part.Length > 0) widest = Mathf.Max(widest, measure.GetPreferredWidth(part, single) / scale);
        }
        if (lines.Length == 0) widest = measure.GetPreferredWidth(plain, single) / scale;
        return new Vector2(widest, height);
    }

    // ---------------------------------------------------------------- Construction
    private static T Make<T>(string name, Transform parent, int layer, bool graphic = true) where T : Component
    {
        // T is RectTransform for a plain container, otherwise a Graphic.
        var host = graphic ? new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T)) : new GameObject(name, typeof(RectTransform));
        host.layer = layer;
        host.transform.SetParent(parent, false);
        var made = host.GetComponent<T>();
        if (made is Graphic drawn) drawn.raycastTarget = false;
        return made;
    }
    private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
}
