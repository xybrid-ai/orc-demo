using UnityEngine;

public sealed class GatekeeperBarrier : MonoBehaviour
{
    public GatekeeperController gatekeeper;
    public Transform hinge;
    public Transform secondHinge;
    public float openingAngle = -92;
    [Tooltip("Seconds the iron latch holds the doors shut (just before they swing), so the latch sound leads the creak.")]
    public float latchLead = .22f;
    private Quaternion closed, secondClosed;
    private bool open;
    private float latchUntil;
    public bool IsOpen => open;
    // The gate has been released but its latch is still catching: the doors have not started to swing yet.
    public bool IsLatchHolding => open && Time.unscaledTime < latchUntil;
    public bool IsFullyOpen => open && hinge != null && Quaternion.Angle(hinge.localRotation, closed * Quaternion.Euler(0, openingAngle, 0)) < .1f
        && (secondHinge == null || Quaternion.Angle(secondHinge.localRotation, secondClosed * Quaternion.Euler(0, -openingAngle, 0)) < .1f);

    private void Awake()
    {
        if (hinge != null) closed = hinge.localRotation;
        if (secondHinge != null) secondClosed = secondHinge.localRotation;
    }
    private void OnEnable() { if (gatekeeper != null) gatekeeper.Changed += Refresh; }
    private void OnDisable() { if (gatekeeper != null) gatekeeper.Changed -= Refresh; }
    private void Refresh()
    {
        bool want = gatekeeper.GateOpenRequested;
        if (want && !open) latchUntil = Time.unscaledTime + Mathf.Max(0, latchLead);
        else if (!want) latchUntil = 0;
        open = want;
    }
    // The doors are where the encounter wants them (not swinging).
    public bool AtRest => hinge == null || Quaternion.Angle(hinge.localRotation, closed * Quaternion.Euler(0, open ? openingAngle : 0, 0)) < .1f;
    // A new approach starts with the doors already where the new encounter wants them (closed), not swinging shut in view.
    public void Settle()
    {
        if (gatekeeper != null) Refresh();
        latchUntil = 0;
        if (hinge != null) hinge.localRotation = closed * Quaternion.Euler(0, open ? openingAngle : 0, 0);
        if (secondHinge != null) secondHinge.localRotation = secondClosed * Quaternion.Euler(0, open ? -openingAngle : 0, 0);
    }
    private void Update()
    {
        if (hinge == null) return;
        if (open && Time.unscaledTime < latchUntil) return;
        Quaternion target = closed * Quaternion.Euler(0, open ? openingAngle : 0, 0);
        hinge.localRotation = Quaternion.RotateTowards(hinge.localRotation, target, Time.unscaledDeltaTime * 150);
        if (secondHinge != null)
        {
            Quaternion secondTarget = secondClosed * Quaternion.Euler(0, open ? -openingAngle : 0, 0);
            secondHinge.localRotation = Quaternion.RotateTowards(secondHinge.localRotation, secondTarget, Time.unscaledDeltaTime * 150);
        }
        if (IsFullyOpen) gatekeeper.NotifyGateOpened(); // Ends a wait for the gate; entering the camp needs it open too.
    }
}
