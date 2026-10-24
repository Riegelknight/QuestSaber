// ==============================================================================
//  RotatingLaserHandler - Rotates laser targets (port, GUID-faithful).
// ==============================================================================
//  The filename/GUID stay identical to ArcViewer (RotatingLaserHandler.cs.meta) so
//  that the ported environment prefabs keep their script reference.
//  `targets`/`eventType`/`rotationAxis` are exactly the serialized names.
// ==============================================================================
using System.Collections.Generic;
using UnityEngine;

namespace QuestSaber.Environment
{
    public class RotatingLaserHandler : MonoBehaviour
    {
        [SerializeField] protected List<Transform> targets;
        [SerializeField] protected LightEventType eventType;
        [SerializeField] protected RotationAxis rotationAxis;

        protected List<Vector3> defaultRotations = new List<Vector3>();

        /// <summary>Valid targets only (null/destroyed slots of the serialized list are
        /// dropped); index-parallel to <see cref="defaultRotations"/>.</summary>
        protected List<Transform> activeTargets = new List<Transform>();

        public virtual void UpdateLaserRotations(LaserSpeedEvent laserSpeedEvent, LightEventType type)
        {
            if (type != eventType) return;

            if (laserSpeedEvent == null)
            {
                ResetRotations();
                return;
            }

            for (int i = 0; i < activeTargets.Count; i++)
            {
                float angle = laserSpeedEvent.GetLaserRotation(EnvironmentClock.CurrentTime, i);
                SetLaserRotation(activeTargets[i], angle, defaultRotations[i]);
            }
        }

        protected void ResetRotations()
        {
            for (int i = 0; i < activeTargets.Count; i++)
                SetLaserRotation(activeTargets[i], 0f, defaultRotations[i]);
        }

        protected void SetLaserRotation(Transform target, float angle, Vector3 defaultRotation)
        {
            Vector3 rotation = defaultRotation;
            switch (rotationAxis)
            {
                case RotationAxis.X: rotation.x = angle; break;
                case RotationAxis.Y: rotation.y = angle; break;
                case RotationAxis.Z: rotation.z = angle; break;
            }
            target.localEulerAngles = rotation;
        }

        protected virtual void Start()
        {
            EnvironmentLightManager.OnLaserRotationsChanged += UpdateLaserRotations;

            // Only the VALID targets go into the rotated list. defaultRotations was
            // previously filled per non-null entry but indexed with the RAW targets
            // index, so a single null/destroyed slot shifted both lists apart and
            // threw out of range every event frame. Binding defaultRotation to the
            // same filtered list at the same index keeps them aligned by design.
            activeTargets.Clear();
            defaultRotations.Clear();
            if (targets == null) return;
            foreach (Transform target in targets)
            {
                if (target == null) continue;
                activeTargets.Add(target);
                defaultRotations.Add(target.localEulerAngles);
            }
        }

        protected virtual void OnDestroy()
        {
            EnvironmentLightManager.OnLaserRotationsChanged -= UpdateLaserRotations;
        }

        public enum RotationAxis { X, Y, Z }
    }
}
