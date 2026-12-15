using UnityEngine;
using UnityEngine.Rendering;

// Small world-space effects on the flanks. The middle stays clear for the camera and Trola's walk.
public sealed class MarshAir : MonoBehaviour
{
    public Transform sedge, torches;
    public Material mist, glint;

    private struct Clump
    {
        public Transform root;
        public Quaternion rest;
        public float phase;
    }

    private Clump[] rushes;

    private void Awake()
    {
        rushes = new Clump[sedge ? sedge.childCount : 0];
        for (int i = 0; i < rushes.Length; i++)
        {
            var t = sedge.GetChild(i);
            rushes[i] = new Clump { root = t, rest = t.localRotation, phase = .65f * t.position.x + .32f * t.position.z };
        }

        for (int side = -1; side <= 1; side += 2)
        {
            Drift("Woodland haze", new Vector3(side * 10, 1.9f, -10), new Vector3(8, 2, 6), true);
            Drift("Bank mist", new Vector3(side * 5.8f, .39f, 3.8f), new Vector3(4, .36f, 7), true);
            Drift("Marsh flies", new Vector3(side * 3.2f, .64f, 5.9f), new Vector3(2.6f, .8f, 4), false);
        }
        // The same 5.95 m local flame socket as the gate torches.
        if (torches && glint)
            foreach (Transform torch in torches) Beacon(torch.TransformPoint(Vector3.up * 5.95f));
    }

    private void Update()
    {
        float t = Time.time;
        foreach (var tuft in rushes)
        {
            if (!tuft.root) continue;
            float breeze = .6f * Mathf.Sin(1.4f * t + tuft.phase) + .23f * Mathf.Sin(2.7f * t + 2.4f * tuft.phase);
            tuft.root.localRotation = Quaternion.Euler(.38f * breeze, 0, breeze) * tuft.rest;
        }
    }

    private ParticleSystem Plume(string label, Vector3 at, Material material, float life, float rate)
    {
        var go = new GameObject(label, typeof(ParticleSystem));
        go.transform.SetParent(transform, false);
        go.transform.position = at;
        var ps = go.GetComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = life;
        main.loop = true;
        main.prewarm = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * .63f, life);
        main.startSpeed = 0;
        main.maxParticles = Mathf.CeilToInt(life * rate) + 2;
        var emission = ps.emission;
        emission.rateOverTime = rate;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .38f), new GradientAlphaKey(0, 1) });
        fade.color = gradient;
        return ps;
    }

    private void Drift(string label, Vector3 centre, Vector3 box, bool haze)
    {
        var material = haze ? mist : glint;
        if (!material) return;
        var ps = Plume(label, centre, material, haze ? 15 : 3.6f, haze ? 1.1f : 3.2f);
        var main = ps.main;
        main.startColor = haze ? new Color(.36f, .49f, .56f, .17f) : new Color(.7f, 1, .48f, .74f);
        main.startSize3D = haze;
        if (haze)
        {
            main.startSizeX = new ParticleSystem.MinMaxCurve(3.4f, 6.5f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(.35f, 1.15f);
        }
        else main.startSize = new ParticleSystem.MinMaxCurve(.015f, .042f);
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = box;
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = -.08f;
        velocity.y = haze ? .009f : .053f;
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = haze ? .035f : .11f;
        noise.frequency = .7f;
        noise.scrollSpeed = .32f;
        ps.Play();
    }

    private void Beacon(Vector3 at)
    {
        var ps = Plume("Distant watch fire", at, glint, .85f, 9);
        var main = ps.main;
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(.057f, .09f);
        main.startSizeY = new ParticleSystem.MinMaxCurve(.1f, .17f);
        main.startColor = new Color(1, .46f, .13f, .4f);
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .03f;
        var velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.y = .12f;
        ps.Play();
    }
}
