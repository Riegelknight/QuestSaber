// ==============================================================================
//  RingZoomHandler - Moves rings during the zoom event (port, GUID-faithful).
// ==============================================================================
//  The filename/GUID stay identical to ArcViewer (RingZoomHandler.cs.meta) so that
//  ported prefabs keep their script reference. `firstRingPos` is exactly the
//  serialized name.
// ==============================================================================
using System.Collections.Generic;
using UnityEngine;

namespace QuestSaber.Environment
{
    public class RingZoomHandler : MonoBehaviour
    {
        [SerializeField] private float firstRingPos;

        private readonly List<Transform> rings = new List<Transform>();

        public void UpdateRingZoom(float step)
        {
            for (int i = 0; i < rings.Count; i++)
            {
                Transform ring = rings[i];
                float ringPosition = firstRingPos + (step * i);
                var pos = GetTargetPosition(ring, ringPosition);
                // Change-guard: the zoom event fires 1x per frame in the animated mode,
                // even when the rings already sit at the target - rewriting localPosition
                // without change marks every ring transform dirty for nothing.
                Vector3 current = ring.localPosition;
                if ((current - pos).sqrMagnitude < 1e-8f) continue;
                ring.localPosition = pos;
            }
        }

        private Vector3 GetTargetPosition(Transform target, float zPos)
        {
            Vector3 position = target.localPosition;
            position.z = zPos;
            return position;
        }

        private void OnEnable()
        {
            EnvironmentRingManager.OnRingZoomPositionChanged += UpdateRingZoom;

            if (rings.Count == 0)
            {
                foreach (Transform child in transform) rings.Add(child);
            }
        }

        private void OnDisable()
        {
            EnvironmentRingManager.OnRingZoomPositionChanged -= UpdateRingZoom;
        }
    }
}
