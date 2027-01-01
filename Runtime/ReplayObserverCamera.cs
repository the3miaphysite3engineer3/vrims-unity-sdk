using UnityEngine;

namespace VRiMS.Replay
{
    /// Desktop-only review camera. The source camera and recorded scene are never moved.
    public sealed class ReplayObserverCamera : MonoBehaviour
    {
        Camera observer, source;
        Transform trainee, patient;
        Vector3 position, focus, initialFocus, initialOffset, offset;
        bool configured;
        public int Revision { get; private set; }
        public bool Active => observer && observer.enabled;
        public bool TraineeVisible
        {
            get
            {
                if (!Active || !trainee) return false;
                var p = observer.WorldToViewportPoint(trainee.position);
                return p.z > observer.nearClipPlane && p.x > .05f && p.x < .95f && p.y > .05f && p.y < .95f;
            }
        }
        public bool PatientVisible
        {
            get
            {
                if (!Active || !patient) return false;
                var p = observer.WorldToViewportPoint(patient.position);
                return p.z > observer.nearClipPlane && p.x > .05f && p.x < .95f && p.y > .05f && p.y < .95f;
            }
        }
        public void Configure(Camera original, Transform recordedTrainee, Transform recordedPatient)
        {
            if (!original || !recordedTrainee || !recordedPatient) return;
            source = original; trainee = recordedTrainee; patient = recordedPatient;
            var obj = new GameObject("VRiMS replay observer camera");
            obj.transform.SetParent(transform, false);
            observer = obj.AddComponent<Camera>();
            observer.CopyFrom(source);
            observer.stereoTargetEye = StereoTargetEyeMask.None;
            observer.cullingMask |= 1; // SDK pose markers are on the Default layer.
            observer.targetTexture = null;
            observer.rect = new Rect(0, 0, 1, 1);
            observer.depth = 1000f;
            observer.tag = "Untagged";
            observer.nearClipPlane = .03f;
            observer.orthographic = false;
            observer.fieldOfView = 60f;
            observer.enabled = false;
            var horizontal = Vector3.ProjectOnPlane(source.transform.forward, Vector3.up).normalized;
            if (horizontal.sqrMagnitude < .001f) horizontal = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, horizontal).normalized;
            focus = (trainee.position + patient.position) * .5f;
            float separation = Vector3.Distance(trainee.position, patient.position);
            float distance = Mathf.Clamp(2f + separation * .5f, 2f, 4f);
            position = focus - horizontal * (distance * .85f) - right * (distance * .65f) + Vector3.up * .55f;
            initialFocus = focus;
            offset = initialOffset = position - focus;
            observer.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus-position, Vector3.up));
            configured = true;
        }
        void RefreshView()
        {
            if (!configured || !observer) return;
            observer.transform.SetPositionAndRotation(focus + offset, Quaternion.LookRotation(-offset, Vector3.up));
            Revision++;
        }
        public void Orbit(float yaw, float pitch)
        {
            if (!Active || !float.IsFinite(yaw) || !float.IsFinite(pitch)) return;
            var rotated = Quaternion.AngleAxis(Mathf.Clamp(yaw, -30f, 30f), Vector3.up) * offset;
            var right = Vector3.Cross(Vector3.up, rotated).normalized;
            if (right.sqrMagnitude > .001f)
            {
                var proposed = Quaternion.AngleAxis(Mathf.Clamp(pitch, -30f, 30f), right) * rotated;
                if (Mathf.Abs(Vector3.Dot(proposed.normalized, Vector3.up)) < .985f) rotated = proposed;
            }
            offset = rotated;
            RefreshView();
        }
        public void Pan(float horizontal, float vertical)
        {
            if (!Active || !float.IsFinite(horizontal) || !float.IsFinite(vertical)) return;
            var delta = observer.transform.right * Mathf.Clamp(horizontal, -.5f, .5f) + observer.transform.up * Mathf.Clamp(vertical, -.5f, .5f);
            focus = initialFocus + Vector3.ClampMagnitude(focus + delta - initialFocus, 3f);
            RefreshView();
        }
        public void Zoom(float factor)
        {
            if (!Active || !float.IsFinite(factor) || factor <= 0f) return;
            offset = offset.normalized * Mathf.Clamp(offset.magnitude * Mathf.Clamp(factor, .5f, 2f), .65f, 8f);
            RefreshView();
        }
        public void ResetView()
        {
            if (!Active) return;
            focus = initialFocus; offset = initialOffset;
            RefreshView();
        }
        public void SetImmersive(bool immersive)
        {
            if (observer) observer.enabled = configured && !immersive;
        }
        void OnDestroy()
        {
            if (!observer) return;
            if (Application.isPlaying) Destroy(observer.gameObject);
            else DestroyImmediate(observer.gameObject);
        }
    }
}
