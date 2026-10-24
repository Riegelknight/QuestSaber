// ==============================================================================
//  RingHandler - rotates a ring light body (port, GUID-faithful).
// ==============================================================================
//  File name/GUID remain identical to ArcViewer (RingHandler.cs.meta), so that the
//  adopted ring prefabs keep their script reference. `bigRing`/`id` are
//  1:1 the serialized names and are set per ring instance in the prefab/scene.
// ==============================================================================
using UnityEngine;

namespace QuestSaber.Environment
{
    public class RingHandler : MonoBehaviour
    {
        [SerializeField] private bool bigRing;
        [SerializeField] private int id;

        public void UpdateRingRotations(RingRotationEventArgs eventArgs)
        {
            if ((!bigRing && !eventArgs.affectSmallRings) || (bigRing && !eventArgs.affectBigRings))
                return;

            RingRotationEvent current = null;
            for (int i = eventArgs.currentEventIndex; i >= 0; i--)
            {
                if (eventArgs.events[i].StartInfluenceTime(id) <= EnvironmentClock.CurrentTime)
                {
                    current = eventArgs.events[i];
                    break;
                }
            }

            if (current == null)
            {
                float defaultAngle = bigRing ? EnvironmentRingManager.BigRingStartAngle : EnvironmentRingManager.SmallRingStartAngle;
                float defaultStep = bigRing ? EnvironmentRingManager.BigRingStartStep : EnvironmentRingManager.SmallRingStartStep;
                SetRotation(defaultAngle + (defaultStep * id));
                return;
            }

            SetRotation(current.GetRingAngle(EnvironmentClock.CurrentTime, id));
        }

        private void SetRotation(float angle)
        {
            angle %= 360f;
            // Change-guard: the events fire up to 4x per frame in the animated mode, even
            // when nothing changed for THIS ring - rewriting localEulerAngles every time
            // marks the whole ring hierarchy dirty (matrix recompute for hundreds of rings)
            // with no visual difference.
            var eulerAngles = transform.localEulerAngles;
            if (Mathf.Abs(Mathf.DeltaAngle(eulerAngles.z, angle)) < 0.001f) return;
            eulerAngles.z = angle;
            transform.localEulerAngles = eulerAngles;
        }

        private void OnEnable()
        {
            EnvironmentRingManager.OnRingRotationsChanged += UpdateRingRotations;
        }

        private void OnDisable()
        {
            EnvironmentRingManager.OnRingRotationsChanged -= UpdateRingRotations;
        }
    }
}
