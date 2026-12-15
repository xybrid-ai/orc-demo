using System;
using UnityEngine;

// One side step away from the entry path, and the same footfalls in reverse if
// Trola bars the way again. Sampled over the fresh idle, before his upper body.
internal sealed class TrolaGateStep
{
    private readonly Transform actor;
    private readonly Leg left, right;
    private float phase;
    public Vector3 Home { get; private set; }
    public Quaternion Facing { get; private set; }
    public float PassSide { get; private set; }
    public float Reveal => Ease(0, 1, phase);
    public float Turn { get; private set; }

    public TrolaGateStep(Transform actor, Func<HumanBodyBones, Transform> bone)
    {
        this.actor = actor;
        left = new Leg(bone(HumanBodyBones.LeftUpperLeg), bone(HumanBodyBones.LeftLowerLeg), bone(HumanBodyBones.LeftFoot));
        right = new Leg(bone(HumanBodyBones.RightUpperLeg), bone(HumanBodyBones.RightLowerLeg), bone(HumanBodyBones.RightFoot));
    }

    public void Restore()
    {
        if (phase > 0 && actor != null) actor.SetPositionAndRotation(Home, Facing);
        phase = Turn = 0;
    }

    public void Sample(bool open, float dt)
    {
        if (phase == 0)
        {
            if (!open) return;
            actor.GetPositionAndRotation(out var home, out var facing);
            Home = home; Facing = facing;
            var director = ExperienceDirector.Instance;
            PassSide = director != null && director.passSide < 0 ? -1 : 1;
        }
        phase = Mathf.MoveTowards(phase, open ? 1 : 0, dt / (open ? 1.12f : .85f));

        // Turn on the latch, transfer weight as the doors swing, then draw the
        // trailing foot in. Bend both knees through the widest part of the stance.
        Vector3 travel = Facing * new Vector3(-.55f * PassSide, 0, -.18f);
        float across = Ease(.12f, .87f, phase);
        float dip = Mathf.Sin(Mathf.PI * across);
        Turn = 21 * PassSide * Ease(.03f, .72f, phase);
        actor.SetPositionAndRotation(Home + travel * across - Vector3.up * (.07f * dip),
            Facing * Quaternion.Euler(0, Turn, 0));
        if (phase <= 0 || phase >= 1) return;

        float lead = Ease(.07f, .49f, phase), follow = Ease(.49f, .95f, phase);
        left.Place(this, travel, PassSide > 0 ? lead : follow);
        right.Place(this, travel, PassSide > 0 ? follow : lead);
    }

    private static float Ease(float start, float end, float value) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, value));

    private readonly struct Leg
    {
        private readonly Transform hip, knee, foot;

        public Leg(Transform hip, Transform knee, Transform foot)
        {
            this.hip = hip; this.knee = knee; this.foot = foot;
        }

        // Move the ankle along its own arc, keeping the planted foot in the idle
        // pose at its mark. Solve the knee in the rig's existing bend direction.
        public void Place(TrolaGateStep step, Vector3 travel, float stride)
        {
            if (hip == null || knee == null || foot == null) return;
            Quaternion yaw = Quaternion.AngleAxis(21 * step.PassSide * stride - step.Turn, Vector3.up);
            Quaternion sole = yaw * foot.rotation;
            Vector3 target = step.Home + travel * stride + yaw * (foot.position - step.actor.position)
                + Vector3.up * (.075f * Mathf.Sin(Mathf.PI * stride));
            Vector3 thigh = knee.position - hip.position, shin = foot.position - knee.position;
            Vector3 reach = target - hip.position;
            float distance = reach.magnitude;
            if (distance < .001f) return;
            Vector3 axis = reach / distance;
            Vector3 bend = Vector3.ProjectOnPlane(thigh, thigh + shin);
            if (bend.sqrMagnitude < 1e-6f) bend = step.actor.forward;
            bend = Vector3.ProjectOnPlane(bend, axis).normalized;
            float along = (thigh.sqrMagnitude - shin.sqrMagnitude + distance * distance) / (2 * distance);
            float height = Mathf.Sqrt(Mathf.Max(0, thigh.sqrMagnitude - along * along));
            hip.rotation = Quaternion.FromToRotation(thigh, axis * along + bend * height) * hip.rotation;
            knee.rotation = Quaternion.FromToRotation(foot.position - knee.position, target - knee.position) * knee.rotation;
            foot.rotation = sole;
        }
    }
}
