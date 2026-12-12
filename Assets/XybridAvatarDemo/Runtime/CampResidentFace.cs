using UnityEngine;

// A few silent expressions for the background rigs. The body clips supply the timing.
internal sealed class CampResidentFace
{
    private enum Gesture { Watch, Scan, Listen, Drink, Talk, Laugh, Rest, Yawn, Stretch }
    private readonly Gesture[] gestures;
    private readonly SkinnedMeshRenderer skin;
    private readonly Pair upperLids, lowerLids, squint, smile, cheeks, brows;
    private readonly int jaw, pucker;

    public static CampResidentFace Bind(string role, CampResident.Beat[] routine, Renderer[] renderers)
    {
        if (routine == null || routine.Length == 0) return null;
        if (role != "West lookout" && role != "East lookout" && role != "Fireside drinker"
            && role != "Seated storyteller" && role != "Tent walker") return null;
        foreach (var renderer in renderers)
            if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null && Index(skin.sharedMesh, "eyeBlinkUpperLeft") >= 0)
                return new CampResidentFace(role, routine, skin);
        return null;
    }

    private CampResidentFace(string role, CampResident.Beat[] routine, SkinnedMeshRenderer skin)
    {
        this.skin = skin;
        var mesh = skin.sharedMesh;
        upperLids = new Pair(mesh, "eyeBlinkUpper"); lowerLids = new Pair(mesh, "eyeBlinkLower");
        squint = new Pair(mesh, "eyeSquint"); smile = new Pair(mesh, "mouthSmile");
        cheeks = new Pair(mesh, "cheekSquint"); brows = new Pair(mesh, "browOuterUp");
        jaw = Index(mesh, "jawOpen"); pucker = Index(mesh, "mouthPucker");

        gestures = new Gesture[routine.Length];
        for (int i = 0; i < routine.Length; i++)
        {
            var beat = routine[i];
            string clip = beat.clip != null ? beat.clip.name : "";
            switch (role)
            {
                // Both seated Mixamo takes are named mixamo.com. The story loops and the laugh plays once.
                case "Seated storyteller": gestures[i] = beat.loop ? Gesture.Talk : Gesture.Laugh; break;
                case "Fireside drinker": gestures[i] = clip.Contains("Drink_Sip") || clip.Contains("Drink_Swig") ? Gesture.Drink : Gesture.Listen; break;
                case "Tent walker": gestures[i] = clip.Contains("Yawn") ? Gesture.Yawn : clip.Contains("Stretch") ? Gesture.Stretch : Gesture.Rest; break;
                default: gestures[i] = clip.Contains("Look_") ? Gesture.Scan : Gesture.Watch; break;
            }
        }
    }

    public void Pose(int beat, float local, float duration, float clock)
    {
        if (skin == null || beat >= gestures.Length) return;
        // Vary the intervals without a timer that needs to run while off screen.
        float blinkTime = Mathf.Repeat(clock, 11.7f);
        if (blinkTime >= 7.8f) blinkTime -= 7.8f; else if (blinkTime >= 3.1f) blinkTime -= 3.1f;
        float blink = Pulse(blinkTime, 0, .07f, .10f, .22f);
        float t = local / duration;
        float lids = 0, narrow = 0;
        var gesture = gestures[beat];
        switch (gesture)
        {
            case Gesture.Watch: case Gesture.Scan:
                narrow = .10f + (gesture == Gesture.Scan ? .18f * Pulse(t, 0, .28f, .65f, 1) : 0);
                break;
            case Gesture.Listen: case Gesture.Drink:
                float sip = gesture == Gesture.Drink ? Pulse(t, .12f, .36f, .60f, .84f) : 0;
                lids = .38f * sip;
                Smile(.16f * (1 - sip));
                if (pucker >= 0) skin.SetBlendShapeWeight(pucker, 30 * sip);
                break;
            case Gesture.Talk:
                // Clusters of syllables with a breath between phrases and a small brow accent.
                float phrase = Pulse(Mathf.Repeat(local, 3.7f), 0, .25f, 2.55f, 3.2f) * Mathf.SmoothStep(0, 1, (duration - local) / .35f);
                Open(phrase * (.16f + .10f * Mathf.Sin(local * 21) + .06f * Mathf.Sin(local * 13)));
                brows.Write(skin, .24f * phrase * (.5f + .5f * Mathf.Sin(local * 3.4f)));
                Smile(.15f);
                break;
            case Gesture.Laugh:
                float laugh = Pulse(t, 0, .16f, .68f, .96f);
                float burst = Pulse(Mathf.Repeat(local, 2.1f), 0, .27f, 1.3f, 2);
                Open(laugh * (.12f + burst * (.24f + .13f * Mathf.Sin(local * 19))));
                brows.Write(skin, .15f * laugh);
                Smile(.15f + .42f * laugh);
                narrow = .45f * laugh; lids = .22f * laugh;
                break;
            case Gesture.Rest: case Gesture.Yawn: case Gesture.Stretch:
                float effort = Pulse(t, .10f, .38f, .58f, .90f);
                float yawn = gesture == Gesture.Yawn ? effort : 0;
                Open(.56f * yawn);
                brows.Write(skin, .25f * yawn);
                lids = .14f + .70f * yawn;
                if (gesture == Gesture.Stretch) narrow = .42f * effort;
                break;
        }
        upperLids.Write(skin, Mathf.Lerp(lids, 1, blink)); lowerLids.Write(skin, .25f * blink);
        squint.Write(skin, narrow * (1 - blink));
    }

    private void Open(float amount) { if (jaw >= 0) skin.SetBlendShapeWeight(jaw, amount * 100); }
    private void Smile(float amount) { smile.Write(skin, amount); cheeks.Write(skin, amount * .55f); }

    private static float Pulse(float t, float start, float peak, float hold, float end) =>
        Mathf.SmoothStep(0, 1, (t - start) / (peak - start)) * Mathf.SmoothStep(0, 1, (end - t) / (end - hold));

    // Each GoblinFighter mesh has its own channel order. Resolve once, and allow missing optional shapes.
    private static int Index(Mesh mesh, string name)
    {
        int i = mesh.GetBlendShapeIndex("MESHBlends." + name);
        return i >= 0 ? i : mesh.GetBlendShapeIndex(name);
    }

    private readonly struct Pair
    {
        private readonly int left, right;
        public Pair(Mesh mesh, string name) { left = Index(mesh, name + "Left"); right = Index(mesh, name + "Right"); }
        public void Write(SkinnedMeshRenderer skin, float value)
        {
            if (left >= 0) skin.SetBlendShapeWeight(left, value * 100);
            if (right >= 0) skin.SetBlendShapeWeight(right, value * 100);
        }
    }
}
