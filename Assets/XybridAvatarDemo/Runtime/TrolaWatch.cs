using UnityEngine;

// Trola starts at the fire and intercepts the traveller. Drive the whole beat by distance along the
// road so preparing speech can hold indefinitely and the first challenge always finds him in place.
internal sealed class TrolaWatch
{
    private readonly RoadApproach road;
    private readonly Transform actor;
    private readonly AnimationClip walk;
    private readonly Vector3 home, post, scale;
    private readonly Quaternion facing, resting, heading;
    private readonly float walkSeconds;
    private readonly Transform[] rig;
    private readonly Quaternion[] idleRotations;
    private readonly Vector3[] idlePositions;

    public float Hands { get; private set; }
    public float LookUp { get; private set; }
    public float Alert { get; private set; }
    public float Guard { get; private set; }
    public float Eyes { get; private set; }

    public TrolaWatch(RoadApproach road, Transform actor, Transform stand, AnimationClip walk)
    {
        this.road = road;
        this.actor = actor;
        this.walk = walk;
        home = actor.position;
        facing = actor.rotation;
        scale = actor.localScale;
        post = stand.position;
        resting = stand.rotation;
        heading = Quaternion.LookRotation(home - post);
        // The camp residents use the same 1.368 m/s in-place Sidekick walk at unit scale.
        walkSeconds = Vector3.Distance(home, post) / (1.368f * scale.x);
        rig = actor.GetComponentsInChildren<Transform>(true);
        idleRotations = new Quaternion[rig.Length];
        idlePositions = new Vector3[rig.Length];
    }

    public void Restore()
    {
        if (actor == null) return;
        actor.SetPositionAndRotation(home, facing);
        actor.localScale = scale;
    }

    // After the avatar's idle sample, before the performer's additive bones. Return false once
    // he has planted his feet, including a cut to the portrait on Skip.
    public bool Sample()
    {
        float p = road.Progress;
        if (p >= .70f || road.Raised(RoadApproach.Cue.Challenge)) return false;
        float Ease(float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, p));

        Eyes = Ease(.374f, .39f);
        LookUp = Ease(.38f, .424f) * (1 - Ease(.63f, .70f));
        Alert = Ease(.38f, .415f) * (1 - Ease(.425f, .505f));
        Guard = Ease(.425f, .56f);
        Hands = 1 - Ease(.415f, .49f);

        // Turn after the glance. Ease the travel over the same intervals as the stride blend.
        float t = Mathf.InverseLerp(.46f, .68f, p);
        const float ramp = .2f;
        float weight = Mathf.Clamp01(Mathf.Min(t, 1 - t) / ramp);
        float distance = t - ramp / 2;
        if (t < ramp) distance = t * t / (2 * ramp);
        else if (t > 1 - ramp) distance = 1 - ramp - (1 - t) * (1 - t) / (2 * ramp);
        distance /= 1 - ramp;
        // Sample by distance to keep the stride in sync if the player's speed changes.
        if (weight > 0) BlendWalk(Mathf.Repeat(distance * walkSeconds, walk.length), weight);
        var turn = Quaternion.Slerp(resting, heading, Ease(.427f, .512f));
        actor.SetPositionAndRotation(Vector3.Lerp(post, home, distance), Quaternion.Slerp(turn, facing, Ease(.604f, .69f)));
        actor.localScale = scale;
        return true;
    }

    private void BlendWalk(float seconds, float weight)
    {
        if (weight >= 1) { walk.SampleAnimation(actor.gameObject, seconds); return; }
        // Index 0 is the actor root. The road owns its position and heading throughout.
        for (int i = 1; i < rig.Length; i++)
            rig[i].GetLocalPositionAndRotation(out idlePositions[i], out idleRotations[i]);
        walk.SampleAnimation(actor.gameObject, seconds);
        for (int i = 1; i < rig.Length; i++)
            rig[i].SetLocalPositionAndRotation(Vector3.Lerp(idlePositions[i], rig[i].localPosition, weight),
                Quaternion.Slerp(idleRotations[i], rig[i].localRotation, weight));
    }
}
