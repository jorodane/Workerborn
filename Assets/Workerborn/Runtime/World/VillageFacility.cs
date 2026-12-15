using UnityEngine;

namespace Workerborn
{
    [DisallowMultipleComponent]
    public sealed class VillageFacility : MonoBehaviour
    {
        [SerializeField, Tooltip("Schedules can use any active facility of this type.")]
        private VillageFacilityType facilityType;
        [SerializeField, Tooltip("Optional standing position within this facility. Seats and crops are found among its children.")]
        private Transform standingPoint;
        [SerializeField, Tooltip("Use the standing point's forward direction while a worker waits here.")]
        private bool faceStandingForward;
        [SerializeField, Range(-180f, 180f), Tooltip("Adjust the facing direction without rotating the standing point or doorway.")]
        private float standingYawOffset;

        [Header("Ignition")]
        [SerializeField, Tooltip("Unique persistent ID. Leave empty for facilities that cannot be lit.")]
        private string ignitionId;
        [SerializeField, Min(1)] private int ignitionRank = 1;
        [SerializeField] private Transform flameAnchor;
        internal string IgnitionId => ignitionId;
        internal int IgnitionRank => Mathf.Max(1, ignitionRank);
        internal Transform FlameAnchor => flameAnchor != null ? flameAnchor : transform;

        internal VillageFacilityType FacilityType => facilityType;
        internal Transform StandingPoint => standingPoint != null ? standingPoint : transform;
        internal Vector3? StandingDirection => faceStandingForward
            ? Quaternion.AngleAxis(standingYawOffset, Vector3.up) * StandingPoint.forward : (Vector3?)null;

        internal void Bind(VillageFacilityType type) => facilityType = type;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(StandingPoint.position, .35f);
            if (StandingDirection is Vector3 direction)
                Gizmos.DrawRay(StandingPoint.position + Vector3.up * .3f, direction);
        }
    }
}
