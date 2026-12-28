using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Places the camera from the map's CameraProfile, optionally following a target.</summary>
    public sealed class WorldStudioCameraRig : MonoBehaviour
    {
        public string type = "quarter_view";
        public float pitch = 50, yaw = 45, distance = 16, fov = 45, eyeHeight = 1.6f;
        public bool collision, is2D;
        public Transform target;

        public static void Pose(WorldStudio.Core.CameraProfile p, bool is2D, float characterHeight, Vector3 feet, float facingYaw, out Vector3 pos, out Quaternion rot, float distanceScale = 1f)
        {
            float dist = (float)p.Distance * distanceScale;
            if (is2D) { pos = new Vector3(feet.x, feet.y, -20); rot = Quaternion.identity; return; }
            Vector3 focus = feet + Vector3.up * (characterHeight * 0.6f);
            switch (p.Type)
            {
                case "first_person": pos = feet + Vector3.up * (characterHeight * 0.92f); rot = Quaternion.Euler(0, facingYaw, 0); return;
                case "third_person": rot = Quaternion.Euler(Mathf.Min((float)p.PitchDegrees, 60f), facingYaw, 0); focus = feet + Vector3.up * characterHeight; break;
                case "top_down": rot = Quaternion.Euler((float)p.PitchDegrees > 60 ? (float)p.PitchDegrees : 89f, (float)p.YawDegrees, 0); break;
                case "side_view": rot = Quaternion.Euler(0, 0, 0); break;
                default: rot = Quaternion.Euler((float)p.PitchDegrees, (float)p.YawDegrees, 0); break;
            }
            pos = focus - rot * Vector3.forward * dist;
            if (p.Collision || p.Type == "third_person")
            {
                RaycastHit h;
                Vector3 dir = pos - focus;
                if (dir.sqrMagnitude > 0.01f && Physics.SphereCast(focus, 0.2f, dir.normalized, out h, dir.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    pos = focus + dir.normalized * Mathf.Max(0.3f, h.distance);
            }
        }

        private void LateUpdate()
        {
            if (target == null) return;
            var p = new WorldStudio.Core.CameraProfile { Type = type, PitchDegrees = pitch, YawDegrees = yaw, Distance = distance, FovDegrees = fov, Collision = collision };
            Vector3 pos; Quaternion rot;
            Pose(p, is2D, eyeHeight / 0.92f, target.position, target.eulerAngles.y, out pos, out rot);
            transform.SetPositionAndRotation(pos, rot);
        }
    }
}
