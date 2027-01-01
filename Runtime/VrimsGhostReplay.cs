#if UNITY_WEBGL && !UNITY_EDITOR && !VRIMS_EXTERNAL_GHOST_REPLAY
using System;
using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Scripting;

// A scene need not reference any SDK component for the linker to visit this assembly.
[assembly: AlwaysLinkAssembly]

namespace VRiMS.Replay
{
    // The server selects the attempt. Never forward the grant to another origin.
    [Preserve]
    public sealed class VrimsGhostReplay : MonoBehaviour
    {
        const string Host = "VRiMS ghost replay";
        const int FrameBytes = 50;
        [DllImport("__Internal")] static extern void VRIMS_SdkGhostState(string json);
        [DllImport("__Internal")] static extern int VRIMS_SdkImmersive();

        [Serializable] sealed class Recording
        {
            public int records, rateHz;
            public string motionB64;
            public Milestone[] events;
        }
        [Serializable] sealed class Milestone { public int tMs; public string kind, name; }
        [Serializable] sealed class Control { public string mode; public float x, y; }
        [Serializable] sealed class State
        {
            public bool ready, playing, visible = true, observerActive;
            public float time, duration, speed = 1;
            public string status = "loading", step = "";
        }

        readonly State state = new State();
        byte[] data;
        int count, rate;
        Milestone[] events;
        Transform root, head, left, right, focus;
        ReplayObserverCamera observer;
        Material markerMaterial;
        float nextReport;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (!Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out var url) ||
                (url.Scheme != "https" && url.Scheme != "http") ||
                Array.IndexOf(url.Query.TrimStart('?').Split('&'), "ghost=1") < 0 ||
                GameObject.Find(Host)) return;
            var receiver = new GameObject(Host).AddComponent<VrimsGhostReplay>();
            var path = url.AbsolutePath.Split('/');
            if (path.Length != 4 || path[1] != "play" || path[2].Length != 64 ||
                !Array.TrueForAll(path[2].ToCharArray(), Uri.IsHexDigit))
            {
                receiver.Unavailable();
                return;
            }
            receiver.StartCoroutine(receiver.Load(new Uri(url, "ghost")));
        }

        IEnumerator Load(Uri uri)
        {
            using (var request = UnityWebRequest.Get(uri))
            {
                request.redirectLimit = 0;
                request.timeout = 45;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success || !Decode(request.downloadHandler.text))
                {
                    Unavailable();
                    yield break;
                }
            }
            var shader = Resources.Load<Shader>("VRiMSReplayMarker");
            if (!shader || !shader.isSupported) { Unavailable(); yield break; }
            markerMaterial = new Material(shader);
            root = new GameObject("Recorded poses").transform;
            root.SetParent(transform, false);
            head = Marker(root, "Head", new Vector3(.18f,.2f,.19f), new Color32(100,223,232,255), PrimitiveType.Sphere);
            var visor = Marker(head, "Facing", new Vector3(.85f,.32f,.4f), new Color32(14,69,93,255));
            visor.localPosition = Vector3.forward * .5f;
            left = Marker(root, "Left", new Vector3(.07f,.08f,.17f), new Color32(255,197,77,255));
            right = Marker(root, "Right", new Vector3(.07f,.08f,.17f), new Color32(255,130,102,255));
            focus = new GameObject("Review focus").transform;
            focus.SetParent(root, false);
            Draw();
            Align();
            state.ready = state.playing = true;
            state.status = "ready";
            Report();
        }

        bool Decode(string json)
        {
            try
            {
                var r = JsonUtility.FromJson<Recording>(json);
                if (r == null || r.rateHz <= 0 || r.records <= 0 || string.IsNullOrEmpty(r.motionB64)) return false;
                data = Convert.FromBase64String(r.motionB64);
                if (data.Length != (long)r.records * FrameBytes) return false;
                count = r.records;
                rate = r.rateHz;
                events = r.events ?? Array.Empty<Milestone>();
                state.duration = count / (float)rate;
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (FormatException) { return false; }
        }

        void OnDestroy()
        {
            if (markerMaterial) Destroy(markerMaterial);
        }

        Transform Marker(Transform parent, string label, Vector3 size, Color color, PrimitiveType shape = PrimitiveType.Cube)
        {
            var obj = GameObject.CreatePrimitive(shape);
            obj.name = label;
            var box = obj.GetComponent<Collider>();
            if (box) { box.enabled = false; Destroy(box); }
            obj.transform.SetParent(parent, false);
            obj.transform.localScale = size;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = markerMaterial;
            var props = new MaterialPropertyBlock();
            props.SetColor("_Color", color);
            renderer.SetPropertyBlock(props);
            return obj.transform;
        }

        void Align()
        {
            var camera = Camera.main;
            if (!camera) camera = FindFirstObjectByType<Camera>();
            var anchor = GameObject.Find("VRiMS Replay Origin") ?? GameObject.Find("Spawn");
            if (anchor) root.SetPositionAndRotation(anchor.transform.position, anchor.transform.rotation);
            else if (camera && camera.transform.parent)
            {
                var parent = camera.transform.parent;
                root.SetPositionAndRotation(parent.position, parent.rotation);
            }
            if (!camera || observer) return;
            focus.position = head.position + head.forward * .6f - Vector3.up * .4f;
            observer = gameObject.AddComponent<ReplayObserverCamera>();
            observer.Configure(camera, head, focus);
            observer.SetImmersive(VRIMS_SdkImmersive() != 0);
        }

        // Little-endian signed shorts. Each tracked device occupies eight shorts.
        int Read(int i) => (short)(data[i] | data[i + 1] << 8);
        void Pose(Transform part, int i)
        {
            var q = new Quaternion(Read(i+6), Read(i+8), Read(i+10), Read(i+12));
            bool tracked = Quaternion.Dot(q,q) > 0;
            part.gameObject.SetActive(tracked);
            if (tracked) part.SetLocalPositionAndRotation(
                new Vector3(Read(i), Read(i+2), Read(i+4)) / 64f, q.normalized);
        }

        void Draw()
        {
            int i = Mathf.Min(count - 1, (int)(state.time * rate)) * FrameBytes;
            Pose(head, i);
            Pose(left, i+16);
            Pose(right, i+32);
        }

        void Update()
        {
            if (!state.ready) return;
            if (!observer) Align();
            if (observer) observer.SetImmersive(VRIMS_SdkImmersive() != 0);
            if (state.playing)
            {
                state.time = Mathf.Min(state.duration, state.time + Time.unscaledDeltaTime * state.speed);
                Draw();
                if (state.time >= state.duration) { state.playing = false; Report(); }
            }
            if ((state.playing && Time.unscaledTime >= nextReport) ||
                state.observerActive != (observer && observer.Active)) Report();
        }

        void Unavailable() { state.status = "unavailable"; Report(); }
        void Report()
        {
            state.observerActive = observer && observer.Active;
            if (events != null)
            {
                state.step = "";
                foreach (var e in events)
                {
                    if (e == null || e.tMs > state.time * 1000 || string.IsNullOrEmpty(e.name) ||
                        e.kind == "scene_state") continue;
                    state.step = e.kind + " \u2014 " + e.name;
                }
            }
            nextReport = Time.unscaledTime + .1f;
            VRIMS_SdkGhostState(JsonUtility.ToJson(state));
        }

        static bool Number(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && float.IsFinite(v);

        [Preserve] public void RequestReplayState(string _) => Report();
        [Preserve] public void SetReplayPlaying(string s)
        {
            if (!state.ready) return;
            state.playing = s == "1";
            if (state.playing && state.time >= state.duration) { state.time = 0; Draw(); }
            Report();
        }
        [Preserve] public void SetReplayVisible(string s)
        {
            if (!state.ready) return;
            root.gameObject.SetActive(state.visible = s == "1");
            Report();
        }
        [Preserve] public void RestartReplay(string _)
        {
            if (!state.ready) return;
            state.time = 0;
            state.playing = true;
            Draw();
            Report();
        }
        [Preserve] public void RecenterReplay(string _)
        {
            if (!state.ready) return;
            Align();
            if (observer) observer.ResetView();
            Report();
        }
        [Preserve] public void SeekReplay(string s)
        {
            if (!state.ready || !Number(s, out float v)) return;
            state.time = Mathf.Clamp(v, 0, state.duration);
            Draw();
            Report();
        }
        [Preserve] public void SetReplaySpeed(string s)
        {
            if (!Number(s, out float v) || !(v == .25f || v == .5f || v == 1 || v == 2 || v == 4)) return;
            state.speed = v;
            Report();
        }
        [Preserve] public void ControlReplayCamera(string s)
        {
            if (!observer || !observer.Active) return;
            Control c;
            try { c = JsonUtility.FromJson<Control>(s); }
            catch (ArgumentException) { return; }
            if (c == null) return;
            switch (c.mode)
            {
                case "orbit": observer.Orbit(c.x, c.y); break;
                case "pan": observer.Pan(c.x, c.y); break;
                case "zoom": observer.Zoom(c.x); break;
                case "reset": observer.ResetView(); break;
            }
            Report();
        }
    }
}
#endif
