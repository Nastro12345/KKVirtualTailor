using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using BepInEx.Configuration;
using UnityEngine;
using KKAPI;
using KKAPI.Studio;

namespace KKSVirtualTailor
{
    [BepInPlugin("local.kks.virtualtailor", "KKS Virtual Tailor", "1.0.0")]
    [BepInProcess(KoikatuAPI.StudioProcessName)]
    [BepInDependency(KoikatuAPI.GUID)]
    public sealed class VirtualTailor : BaseUnityPlugin
    {
        const float DefaultScale = 103.092781f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        bool open, measure, auto, showLine = true, manual = false;
        bool capturedMouse, editPanel, showTicks = true;
        bool helpOpen;
        Vector2 helpScroll;
        bool dragWindow, dragScene, dragWhole = true, sceneEdit, lockCamera, releaseGuard;
        Vector2 windowGrab;
        Vector3 sceneStart;
        Plane scenePlane;
        Vector3[] sceneOriginal;
        int scenePoint;
        float stepCm = 1f, stepPct = 5f, stepDeg = 5f;
        string editMode = "Whole tape";
        readonly Dictionary<string, Vector3[]> undoPaths = new Dictionary<string, Vector3[]>();
        class RawControl
        {
            public Rect rect;
            public float lo, hi;
            public Action<float> apply;
            public string id;
        }

        readonly List<RawControl> rawControls = new List<RawControl>();
        RawControl activeSlider;
        static VirtualTailor instance;
        Harmony harmony;
        int cameraHooks;
        readonly Dictionary<string, Vector3[]> custom = new Dictionary<string, Vector3[]>();
        readonly float[] tiltX = new float[4], tiltZ = new float[4];
        int pointIndex;
        string editLabel = "";
        string[] coordText =
        {
            "0", "0", "0"
        };
        int lineIndex = 0, selectedId = 0;
        float scale = DefaultScale, bustLevel = .72f, underLevel = .55f, waistLevel = .35f, hipLevel = .10f, nextUpdate;
        string scaleText = "103.092781", status = "Select one character and click Measure.", details = "";
        Rect window = new Rect(40, 70, 600, 730);
        Vector2 scroll;
        readonly List<Result> results = new List<Result>();
        Texture2D overlayPixel;
        Mesh scratch;
        Component target;
        Transform root;
        Vector3 origin, right, up, forward;
        float hipY, torsoSpan;
        Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        readonly List<Part> bodyParts = new List<Part>();
        float yMin, yMax, xMin, xMax;
        bool headIncluded;
        class Part
        {
            public Vector3[] v;
            public int[] t;
            public float[] arm;
        }

        class Slice
        {
            public float y, perimeter, width, depth;
            public List<Vector2> hull;
            public Quaternion rotation = Quaternion.identity;
        }

        class Result
        {
            public string label, text;
            public Vector3[] path;
            public Result(string l, string t, Vector3[] p)
            {
                label = l;
                text = t;
                path = p;
            }
        }

        ConfigEntry<KeyboardShortcut> toggleShortcut;
        ConfigEntry<bool> legacyCameraGuard;
        void Awake()
        {
            instance = this;
            legacyCameraGuard = Config.Bind("Compatibility", "LegacyCameraGuard", false, "Also guard camera Update/LateUpdate if the narrow input guard is insufficient. May conflict with other camera plugins. Restart Studio after changing this setting.");
            InstallInputGuard();
            toggleShortcut = Config.Bind("Hotkeys", "ToggleWindowV2", new KeyboardShortcut(KeyCode.Keypad3, KeyCode.LeftControl), "Open or close Virtual Tailor.");
            Logger.LogInfo("KKS Virtual Tailor 1.0.0 loaded; " + toggleShortcut.Value);
        }

        void Update()
        {
            if (toggleShortcut.Value.IsDown())
            {
                open = !open;
                CancelInput();
                if (!open)
                {
                    HideLine();
                }
                else
                    measure = true;
            }
            if (!open)
                return;
            Vector2 mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            PollInput(mouse);
            if (Time.unscaledTime >= nextUpdate)
            {
                nextUpdate = Time.unscaledTime + 1f;
                try
                {
                    Component c = Selected();
                    int id = c == null ? 0 : c.GetInstanceID();
                    if (id != selectedId)
                    {
                        CancelInput();
                        selectedId = id;
                        target = c;
                        manual = false;
                        custom.Clear();
                        undoPaths.Clear();
                        Array.Clear(tiltX, 0, 4);
                        Array.Clear(tiltZ, 0, 4);
                        editLabel = "";
                        measure = true;
                        results.Clear();
                        HideLine();
                    }
                    else if (auto && c != null && custom.Count == 0 && !capturedMouse && !dragScene && !Input.GetMouseButton(0))
                        measure = true;
                }
                catch (Exception e)
                {
                    status = "Selection error: " + e.Message;
                    results.Clear();
                    HideLine();
                }
            }
        }

        void LateUpdate()
        {
            if (open && measure)
            {
                measure = false;
                try
                {
                    Capture();
                }
                catch (Exception e)
                {
                    results.Clear();
                    HideLine();
                    status = "Error: " + e.Message;
                    Logger.LogWarning(e.ToString());
                }
            }
        }

        // Only inspect the two known Studio input classes, not every loaded assembly.
        // Private input callbacks require Harmony/reflection. Never patch unrelated types.
        void InstallInputGuard()
        {
            harmony = new Harmony("local.kks.virtualtailor.input");
            MethodInfo prefix = typeof(VirtualTailor).GetMethod("CameraPrefix", BindingFlags.NonPublic | BindingFlags.Static);
            Assembly studioAssembly = typeof(global::Studio.OCIChar).Assembly;
            PatchInputMethods(studioAssembly.GetType("Studio.CameraControl"), prefix, true);
            PatchInputMethods(studioAssembly.GetType("Studio.GuideMove"), prefix, false);
            Logger.LogInfo("Input guard hooks: " + cameraHooks + "; legacy camera guard: " + legacyCameraGuard.Value);
        }

        void PatchInputMethods(Type type, MethodInfo prefix, bool camera)
        {
            if (type == null)
            {
                Logger.LogWarning("Studio input type not found: " + (camera ? "CameraControl" : "GuideMove"));
                return;
            }
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                bool wanted = camera
                    ? method.Name == "InputKeyProc" || method.Name == "InputMouseProc" || method.Name == "MouseProc"
                      || (legacyCameraGuard.Value && (method.Name == "Update" || method.Name == "LateUpdate"))
                    : method.Name == "AxisMove";
                if (!wanted || method.IsAbstract || method.ContainsGenericParameters || method.ReturnType != typeof(void))
                    continue;
                try
                {
                    harmony.Patch(method, new HarmonyMethod(prefix));
                    cameraHooks++;
                    Logger.LogInfo("Input guard: " + type.FullName + "." + method.Name);
                }
                catch (Exception exception)
                {
                    Logger.LogWarning("Input guard failed: " + method.Name + " " + exception.Message);
                }
            }
        }

        static bool CameraPrefix()
        {
            VirtualTailor p = instance;
            if (p == null || !p.open)
                return true;
            Vector2 m = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            int hit;
            return !(p.lockCamera || p.window.Contains(m) || p.capturedMouse || p.dragScene || p.releaseGuard || (p.sceneEdit && Input.GetMouseButtonDown(0) && p.SceneHit(m, out hit)));
        }

        void CancelInput()
        {
            dragWindow = false;
            dragScene = false;
            activeSlider = null;
            capturedMouse = false;
            releaseGuard = false;
            sceneOriginal = null;
        }

        void PollInput(Vector2 mouse)
        {
            releaseGuard = (capturedMouse || dragScene || dragWindow || activeSlider != null) && (Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1) || Input.GetMouseButtonUp(2));
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2))
                capturedMouse = window.Contains(mouse);
            if (Input.GetMouseButtonDown(0))
            {
                if (window.Contains(mouse))
                {
                    Vector2 local = mouse - new Vector2(window.x, window.y);
                    if (local.y <= 19f)
                    {
                        dragWindow = true;
                        windowGrab = local;
                    }
                    else foreach (RawControl c in rawControls)
                    {
                        if (c.rect.Contains(local))
                        {
                            activeSlider = c;
                            break;
                        }
                    }
                }
                else if (sceneEdit && editPanel && showLine)
                {
                    int hit;
                    if (SceneHit(mouse, out hit))
                        BeginSceneDrag(hit);
                }
            }
            if (Input.GetMouseButton(0))
            {
                if (dragWindow)
                {
                    window.x = Mathf.Clamp(mouse.x - windowGrab.x, 0, Mathf.Max(0, Screen.width - window.width));
                    window.y = Mathf.Clamp(mouse.y - windowGrab.y, 0, Mathf.Max(0, Screen.height - window.height));
                }
                if (activeSlider != null)
                {
                    RawControl c = activeSlider;
                    float f = Mathf.Clamp01((mouse.x - window.x - c.rect.x - 6f) / Mathf.Max(1, c.rect.width - 12f));
                    c.apply(Mathf.Lerp(c.lo, c.hi, f));
                }
                if (dragScene)
                    MoveSceneDrag();
            }
            else
            {
                dragWindow = false;
                activeSlider = null;
                dragScene = false;
                sceneOriginal = null;
            }
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
                capturedMouse = false;
        }

        void RawSlider(string id, float value, float lo, float hi, Action<float> apply)
        {
            Rect r = GUILayoutUtility.GetRect(40, 18, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                rawControls.Add(new RawControl
                {
                    rect = r, lo = lo, hi = hi, apply = apply, id = id
                });
                GUI.Box(new Rect(r.x, r.y + 7, r.width, 5), GUIContent.none);
                float x = r.x + Mathf.InverseLerp(lo, hi, value) * Mathf.Max(1, r.width - 12);
                GUI.Box(new Rect(x, r.y + 2, 12, 15), GUIContent.none);
            }
        }

        bool SceneHit(Vector2 mouse, out int hit)
        {
            hit =-1;
            if (!sceneEdit || !editPanel || !showLine || window.Contains(mouse))
                return false;
            Result r = Current();
            Camera cam = OverlayCamera();
            if (r == null || r.path == null || r.path.Length < 2 || cam == null)
                return false;
            float best = 14f;
            int n = r.path.Length - (Closed(r.path) ? 1 : 0);
            if (!dragWhole)
            {
                for (int i = 0; i < n; i++)
                {
                    Vector3 a = cam.WorldToScreenPoint(r.path[i]);
                    if (a.z <= cam.nearClipPlane)
                        continue;
                    float d = Vector2.Distance(mouse, new Vector2(a.x, Screen.height - a.y));
                    if (d < best)
                    {
                        best = d;
                        hit = i;
                    }
                }
                return hit >= 0;
            }
            for (int i = 1; i < r.path.Length; i++)
            {
                Vector3 a = cam.WorldToScreenPoint(r.path[i - 1]), b = cam.WorldToScreenPoint(r.path[i]);
                if (a.z <= cam.nearClipPlane || b.z <= cam.nearClipPlane)
                    continue;
                Vector2 x = new Vector2(a.x, Screen.height - a.y), y = new Vector2(b.x, Screen.height - b.y), v = y - x;
                float t = Mathf.Clamp01(Vector2.Dot(mouse - x, v) / Mathf.Max(1e-8f, v.sqrMagnitude));
                float d = Vector2.Distance(mouse, x + v * t);
                if (d < best)
                {
                    best = d;
                    hit = i - 1;
                }
            }
            return hit >= 0;
        }

        void BeginSceneDrag(int hit)
        {
            Result r = Current();
            Camera cam = OverlayCamera();
            if (r == null || r.path == null || cam == null)
                return;
            sceneOriginal = (Vector3[])r.path.Clone();
            scenePoint = hit;
            Vector3 pivot = dragWhole ? Pivot(r.path) : r.path[hit];
            scenePlane = new Plane(cam.transform.forward, pivot);
            float d;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (!scenePlane.Raycast(ray, out d))
            {
                sceneOriginal = null;
                return;
            }
            sceneStart = ray.GetPoint(d);
            Remember();
            if (!dragWhole)
                PickPoint(hit);
            dragScene = true;
            capturedMouse = true;
        }

        void MoveSceneDrag()
        {
            Result r = Current();
            Camera cam = OverlayCamera();
            if (r == null || sceneOriginal == null || cam == null)
                return;
            float d;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (!scenePlane.Raycast(ray, out d))
                return;
            Vector3 delta = ray.GetPoint(d) - sceneStart;
            Vector3[] p = (Vector3[])sceneOriginal.Clone();
            if (dragWhole)
            {
                for (int i = 0; i < p.Length; i++)
                    p[i] += delta;
            }
            else
            {
                p[scenePoint] += delta;
                if (scenePoint == 0 && Closed(sceneOriginal))
                    p[p.Length - 1] = p[0];
            }
            SetCustom(p);
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
            if (harmony != null)
                harmony.UnpatchSelf();
            if (scratch != null)
                Destroy(scratch);
            if (overlayPixel != null)
                Destroy(overlayPixel);
        }

        // Keep the original read-only mesh discovery for private/version-specific body members.
        // Only called for rendBody, objBody and objHead. No member values are written.
        static object Member(object x, string name)
        {
            if (x == null)
                return null;
            Type t = x.GetType();
            BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            while (t != null)
            {
                PropertyInfo p = t.GetProperty(name, f | BindingFlags.DeclaredOnly);
                if (p != null && p.GetIndexParameters().Length == 0)
                    return p.GetValue(x, null);
                FieldInfo q = t.GetField(name, f | BindingFlags.DeclaredOnly);
                if (q != null)
                    return q.GetValue(x);
                t = t.BaseType;
            }
            return null;
        }

        // KKSAPI retains the KKAPI namespace. Use its public selection API directly.
        static Component Selected()
        {
            Component selected = null;
            int count = 0;
            foreach (var character in StudioAPI.GetSelectedCharacters())
            {
                if (character == null)
                    continue;
                Component component = character.GetChaControl();
                if (component == null)
                    continue;
                selected = component;
                count++;
                if (count > 1)
                    return null;
            }
            return count == 1 ? selected : null;
        }

        Transform Bone(params string[] names)
        {
            foreach (string n in names)
            {
                Transform t;
                if (bones.TryGetValue(n, out t) && t != null)
                    return t;
            }
            return null;
        }

        static bool IsArm(string s)
        {
            s = s.ToLowerInvariant();
            return s.Contains("arm") || s.Contains("hand") || s.Contains("finger") || s.Contains("thumb") || s.Contains("index") || s.Contains("middle") || s.Contains("ring") || s.Contains("little") || s.Contains("pinky");
        }

        static void Collect(object value, List<SkinnedMeshRenderer> output)
        {
            if (value == null)
                return;
            SkinnedMeshRenderer s = value as SkinnedMeshRenderer;
            if (s != null)
            {
                if (!output.Contains(s))
                    output.Add(s);
                return;
            }
            GameObject g = value as GameObject;
            if (g != null)
            {
                foreach (SkinnedMeshRenderer r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (!output.Contains(r))
                        output.Add(r);
                return;
            }
            IEnumerable e = value as IEnumerable;
            if (e != null && !(value is string))
                foreach (object o in e)
                    Collect(o, output);
        }

        static bool HasSkin(SkinnedMeshRenderer r)
        {
            return r != null && r.sharedMesh != null && r.sharedMesh.vertexCount > 20;
        }

        static SkinnedMeshRenderer Largest(List<SkinnedMeshRenderer> list)
        {
            SkinnedMeshRenderer best = null;
            foreach (SkinnedMeshRenderer r in list)
                if (HasSkin(r) && (best == null || r.sharedMesh.vertexCount > best.sharedMesh.vertexCount))
                    best = r;
            return best;
        }

        Vector3 Local(Vector3 p)
        {
            Vector3 d = p - origin;
            return new Vector3(Vector3.Dot(d, right), Vector3.Dot(d, up), Vector3.Dot(d, forward));
        }

        Vector3 World(Vector3 p)
        {
            return origin + right * p.x + up * p.y + forward * p.z;
        }

        float Weight(BoneWeight w, bool[] arm)
        {
            float r = 0;
            if (w.boneIndex0 >= 0 && w.boneIndex0 < arm.Length && arm[w.boneIndex0])
                r += w.weight0;
            if (w.boneIndex1 >= 0 && w.boneIndex1 < arm.Length && arm[w.boneIndex1])
                r += w.weight1;
            if (w.boneIndex2 >= 0 && w.boneIndex2 < arm.Length && arm[w.boneIndex2])
                r += w.weight2;
            if (w.boneIndex3 >= 0 && w.boneIndex3 < arm.Length && arm[w.boneIndex3])
                r += w.weight3;
            return r;
        }

        Part Bake(SkinnedMeshRenderer r, bool needWeights)
        {
            if (scratch == null)
                scratch = new Mesh();
            scratch.Clear();
            r.BakeMesh(scratch);
            Vector3[] p = scratch.vertices;
            if (p.Length == 0)
                throw new Exception("Empty BakeMesh: " + r.name);
            Part a = new Part();
            a.v = p;
            a.t = scratch.triangles;
            a.arm = new float[p.Length];
            for (int i = 0; i < p.Length; i++)
                a.v[i] = Local(r.transform.TransformPoint(p[i]));
            if (needWeights)
            {
                BoneWeight[] bw = r.sharedMesh.boneWeights;
                Transform[] rb = r.bones;
                bool[] ar = new bool[rb.Length];
                for (int i = 0; i < rb.Length; i++)
                    ar[i] = rb[i] != null && IsArm(rb[i].name);
                if (bw.Length != p.Length)
                    throw new Exception("Bone weights and vertices do not match: " + r.name);
                for (int i = 0; i < p.Length; i++)
                    a.arm[i] = Weight(bw[i], ar);
            }
            return a;
        }

        void Bounds(Part p)
        {
            foreach (Vector3 v in p.v)
            {
                yMin = Mathf.Min(yMin, v.y);
                yMax = Mathf.Max(yMax, v.y);
                xMin = Mathf.Min(xMin, v.x);
                xMax = Mathf.Max(xMax, v.x);
            }
        }

        void Capture()
        {
            Component c = Selected();
            results.Clear();
            bodyParts.Clear();
            HideLine();
            details = "";
            if (c == null)
            {
                target = null;
                selectedId = 0;
                status = "Select exactly one character.";
                return;
            }
            if (selectedId != c.GetInstanceID())
            {
                custom.Clear();
                undoPaths.Clear();
                manual = false;
                editLabel = "";
                Array.Clear(tiltX, 0, 4);
                Array.Clear(tiltZ, 0, 4);
            }
            target = c;
            selectedId = c.GetInstanceID();
            root = c.transform;
            bones.Clear();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!bones.ContainsKey(t.name))
                    bones.Add(t.name, t);
            }
            Transform hips = Bone("cf_j_hips", "cm_j_hips");
            Transform neck = Bone("cf_j_neck", "cm_j_neck", "cf_s_neck");
            if (hips == null || neck == null)
                throw new Exception("Hip/neck bones not found. See diagnostics.");
            origin = hips.position;
            up = root.up.normalized;
            right = root.right.normalized;
            forward = root.forward.normalized;
            hipY = Local(hips.position).y;
            torsoSpan = Local(neck.position).y - hipY;
            if (torsoSpan < .05f)
                throw new Exception("Torso is not upright. Use a neutral standing pose.");
            List<SkinnedMeshRenderer> body = new List<SkinnedMeshRenderer>();
            Collect(Member(c, "rendBody"), body);
            SkinnedMeshRenderer main = Largest(body);
            if (main == null)
            {
                body.Clear();
                Collect(Member(c, "objBody"), body);
                main = Largest(body);
            }
            if (main == null)
                throw new Exception("Main body mesh not found via rendBody/objBody.");
            details = "Body: " + main.name + " / " + main.sharedMesh.name + " / " + main.sharedMesh.vertexCount + " vertices\nRoot: " + root.name + " scale " + root.lossyScale + "\nHips: " + hips.name + "; Neck: " + neck.name + "; torso: " + F(torsoSpan * scale) + " cm\n";
            yMin = xMin = float.PositiveInfinity;
            yMax = xMax = float.NegativeInfinity;
            Part p = Bake(main, true);
            bodyParts.Add(p);
            Bounds(p);
            List<SkinnedMeshRenderer> heads = new List<SkinnedMeshRenderer>();
            Collect(Member(c, "objHead"), heads);
            SkinnedMeshRenderer head = null;
            foreach (SkinnedMeshRenderer h in heads)
            {
                if (!HasSkin(h) || h == main)
                    continue;
                string n = (h.name + " " + h.sharedMesh.name).ToLowerInvariant();
                if (n.Contains("hair") || n.Contains("eye") || n.Contains("brow") || n.Contains("lash") || n.Contains("teeth") || n.Contains("tongue"))
                    continue;
                if (n.Contains("head") || n.Contains("face"))
                {
                    if (head == null || h.sharedMesh.vertexCount > head.sharedMesh.vertexCount)
                        head = h;
                }
            }
            headIncluded = head != null;
            if (headIncluded)
            {
                Part hp = Bake(head, false);
                Bounds(hp);
                details += "Head: " + head.name + " / " + head.sharedMesh.name + "\n";
            }
            else
                details += "Head renderer not resolved; full height omitted\n";
            if (headIncluded)
            {
                float hx = xMax + 5f / scale;
                Add("Vertical height", (yMax - yMin) * scale, new[]
                {
                    World(new Vector3(hx, yMin, 0)), World(new Vector3(hx, yMax, 0))
                });
            }
            Add("Hip to neck (joint distance)", torsoSpan * scale, new[]
            {
                hips.position, neck.position
            });
            if (!manual)
            {
                Transform l = Bone("cf_j_bust02_L", "cf_d_bust02_L"), r = Bone("cf_j_bust02_R", "cf_d_bust02_R");
                float center = .72f;
                if (l != null && r != null)
                    center = Mathf.Clamp((Local((l.position + r.position) * .5f).y - hipY) / torsoSpan, .15f, .90f);
                bustLevel = Search(Mathf.Max(.12f, center - .35f), Mathf.Min(.98f, center + .23f), true, 24, center);
                // Heuristic: narrowest plane in the small region below the selected bust plane.
                waistLevel = Search(-.02f, Mathf.Max(.02f, bustLevel - .15f), false, 20, .10f);
                float lo = waistLevel + .035f, hi = bustLevel - .035f;
                underLevel = hi > lo ? Search(lo, hi, false, 22, (lo + hi) * .5f) : (waistLevel + bustLevel) * .5f;
                hipLevel = Search(-.42f, waistLevel - .025f, true, 20,-.12f);
            }
            Slice bust = At(bustLevel, 0), under = At(underLevel, 1), waist = At(waistLevel, 2), hip = At(hipLevel, 3);
            AddSlice("Bust circumference", bust);
            AddSlice("Underbust circumference", under);
            AddSlice("Waist circumference", waist);
            AddSlice("Hip circumference", hip);
            results.Add(new Result("EU bra size (estimate)", "Verify tape placement", null));
            results.Add(new Result("Bust minus underbust", "—", null));
            if (under != null)
            {
                Add("Auto underbust width", under.width * scale, null);
                Add("Auto underbust depth", under.depth * scale, null);
            }
            if (waist != null)
            {
                Add("Auto waist width", waist.width * scale, null);
                Add("Auto waist depth", waist.depth * scale, null);
            }
            if (hip != null)
                Add("Auto hip width", hip.width * scale, null);
            Dist("Shoulder width (joints)", Bone("cf_j_arm00_L", "cm_j_arm00_L"), Bone("cf_j_arm00_R", "cm_j_arm00_R"));
            foreach (string s in new[]
            {
                "L", "R"
            })
            {
                string name = s == "L" ? "L." : "R.";
                Transform arm = Bone("cf_j_arm00_" + s, "cm_j_arm00_" + s), elbow = Bone("cf_j_forearm01_" + s, "cm_j_forearm01_" + s), hand = Bone("cf_j_hand_" + s, "cm_j_hand_" + s), thigh = Bone("cf_j_thigh00_" + s, "cm_j_thigh00_" + s), knee = Bone("cf_j_leg01_" + s, "cm_j_leg01_" + s), foot = Bone("cf_j_foot_" + s, "cm_j_foot_" + s);
                Dist(name + " upper arm (joints)", arm, elbow);
                Dist(name + " forearm", elbow, hand);
                Chain(name + " arm to wrist", arm, elbow, hand);
                Dist(name + " thigh (joints)", thigh, knee);
                Dist(name + " lower leg", knee, foot);
                Chain(name + " leg to ankle", thigh, knee, foot);
                foreach (string finger in new[]
                {
                    "thumb", "index", "middle", "ring", "little"
                })
                {
                    string fn = finger == "thumb" ? "Thumb" : finger == "index" ? "Index" : finger == "middle" ? "Middle" : finger == "ring" ? "Ring" : "Little";
                    Transform f1 = Bone("cf_j_" + finger + "01_" + s, "cm_j_" + finger + "01_" + s), f2 = Bone("cf_j_" + finger + "02_" + s, "cm_j_" + finger + "02_" + s), f3 = Bone("cf_j_" + finger + "03_" + s, "cm_j_" + finger + "03_" + s), f4 = Bone("cf_j_" + finger + "04_" + s, "cm_j_" + finger + "04_" + s);
                    if (f1 != null && f2 != null && f3 != null && f4 != null) Add(name + " " + fn + " (bones)", (Vector3.Distance(f1.position, f2.position) + Vector3.Distance(f2.position, f3.position) + Vector3.Distance(f3.position, f4.position)) * scale, new[]
                    {
                        f1.position, f2.position, f3.position, f4.position
                    });
                    else
                        Chain(name + " " + fn + " (partial)", f1, f2, f3);
                }
            }
            status = (manual ? "Manual levels" : "Auto levels (experimental)") + ". Current pose; verify tape placement.";
            ApplyCustom();
            UpdateCup();
            if (lineIndex >= results.Count)
                lineIndex = 0;
            ShowLine();
        }

        Slice At(float level)
        {
            return Cut(hipY + torsoSpan * level, Quaternion.identity);
        }

        Slice At(float level, int index)
        {
            return Cut(hipY + torsoSpan * level, Quaternion.Euler(tiltX[index], 0, tiltZ[index]));
        }

        float Search(float lo, float hi, bool max, int count, float fallback)
        {
            float best = max ? float.NegativeInfinity : float.PositiveInfinity, level = fallback;
            for (int i = 0; i <= count; i++)
            {
                float q = Mathf.Lerp(lo, hi, i / (float)count);
                Slice s = At(q);
                if (s != null && (max ? s.perimeter > best : s.perimeter < best))
                {
                    best = s.perimeter;
                    level = q;
                }
            }
            return level;
        }

        static void Edge(Vector3 a, Vector3 b, float wa, float wb, float h, List<Vector2> points)
        {
            float d = a.y - h, e = b.y - h;
            if ((d < 0 && e >= 0) || (e < 0 && d >= 0))
            {
                float t = d / (d - e);
                if (Mathf.Lerp(wa, wb, t) > .55f)
                    return;
                Vector3 v = Vector3.Lerp(a, b, t);
                points.Add(new Vector2(v.x, v.z));
            }
        }

        Slice Cut(float h, Quaternion rotation)
        {
            Quaternion inv = Quaternion.Inverse(rotation);
            Vector3 center = new Vector3(0, h, 0);
            List<Vector2> points = new List<Vector2>();
            foreach (Part p in bodyParts)
            {
                for (int i = 0; i + 2 < p.t.Length; i += 3)
                {
                    int a = p.t[i], b = p.t[i + 1], c = p.t[i + 2];
                    Vector3 A = inv * (p.v[a] - center), B = inv * (p.v[b] - center), C = inv * (p.v[c] - center);
                    if ((A.y < 0 && B.y < 0 && C.y < 0) || (A.y >= 0 && B.y >= 0 && C.y >= 0))
                        continue;
                    Edge(A, B, p.arm[a], p.arm[b], 0, points);
                    Edge(B, C, p.arm[b], p.arm[c], 0, points);
                    Edge(C, A, p.arm[c], p.arm[a], 0, points);
                }
            }
            List<Vector2> hull = Hull(points);
            if (hull.Count < 3)
                return null;
            Slice s = new Slice();
            s.y = h;
            s.rotation = rotation;
            s.hull = hull;
            float xmin = hull[0].x, xmax = xmin, zmin = hull[0].y, zmax = zmin;
            for (int i = 0; i < hull.Count; i++)
            {
                Vector2 v = hull[i];
                s.perimeter += Vector2.Distance(v, hull[(i + 1) % hull.Count]);
                xmin = Mathf.Min(xmin, v.x);
                xmax = Mathf.Max(xmax, v.x);
                zmin = Mathf.Min(zmin, v.y);
                zmax = Mathf.Max(zmax, v.y);
            }
            s.width = xmax - xmin;
            s.depth = zmax - zmin;
            return s;
        }

        static double Cross(Vector2 a, Vector2 b, Vector2 c)
        {
            return ((double)b.x - a.x) * (c.y - a.y) - ((double)b.y - a.y) * (c.x - a.x);
        }

        static List<Vector2> Hull(List<Vector2> p)
        {
            p.Sort(delegate (Vector2 a, Vector2 b)
            {
                int k = a.x.CompareTo(b.x);
                return k != 0 ? k : a.y.CompareTo(b.y);
            });
            List<Vector2> unique = new List<Vector2>();
            foreach (Vector2 v in p)
                if (unique.Count == 0 || (v - unique[unique.Count - 1]).sqrMagnitude > 1e-14f)
                    unique.Add(v);
            List<Vector2> h = new List<Vector2>();
            if (unique.Count < 3)
                return h;
            foreach (Vector2 v in unique)
            {
                while (h.Count >= 2 && Cross(h[h.Count - 2], h[h.Count - 1], v) <= 0)
                    h.RemoveAt(h.Count - 1);
                h.Add(v);
            }
            int lower = h.Count;
            for (int i = unique.Count - 2; i >= 0; i--)
            {
                Vector2 v = unique[i];
                while (h.Count > lower && Cross(h[h.Count - 2], h[h.Count - 1], v) <= 0)
                    h.RemoveAt(h.Count - 1);
                h.Add(v);
            }
            h.RemoveAt(h.Count - 1);
            return h;
        }

        void AddSlice(string label, Slice s)
        {
            if (s == null)
            {
                results.Add(new Result(label, "No section", null));
                return;
            }
            Vector3[] path = new Vector3[s.hull.Count + 1];
            for (int i = 0; i < path.Length; i++)
            {
                Vector2 v = s.hull[i % s.hull.Count];
                path[i] = World(new Vector3(0, s.y, 0) + s.rotation * new Vector3(v.x, 0, v.y));
            }
            Add(label, s.perimeter * scale, path);
        }

        static string F(float n)
        {
            return n.ToString("0.0", Inv);
        }

        static float PathLength(Vector3[] p)
        {
            float len = 0;
            if (p != null)
                for (int i = 1; i < p.Length; i++)
                    len += Vector3.Distance(p[i - 1], p[i]);
            return len;
        }

        void Add(string label, float n, Vector3[] p)
        {
            results.Add(new Result(label, F(p == null ? n : PathLength(p) * scale) + " cm", p));
        }

        Result Find(string label)
        {
            foreach (Result r in results)
                if (r.label == label)
                    return r;
            return null;
        }

        Result Current()
        {
            return lineIndex >= 0 && lineIndex < results.Count ? results[lineIndex] : null;
        }

        static bool Closed(Vector3[] p)
        {
            return p != null && p.Length > 2 && (p[0] - p[p.Length - 1]).sqrMagnitude < 1e-10f;
        }

        void ApplyCustom()
        {
            foreach (Result r in results)
            {
                Vector3[] p;
                if (!custom.TryGetValue(r.label, out p))
                    continue;
                r.path = new Vector3[p.Length];
                for (int i = 0; i < p.Length; i++)
                    r.path[i] = World(p[i]);
                r.text = F(PathLength(r.path) * scale) + " cm [edited]";
            }
        }

        void UpdateCup()
        {
            Result b = Find("Bust circumference"), u = Find("Underbust circumference"), c = Find("EU bra size (estimate)"), d = Find("Bust minus underbust");
            if (c == null || d == null)
                return;
            if (b == null || u == null || b.path == null || u.path == null)
            {
                c.text = "Missing valid sections";
                d.text = "—";
                return;
            }
            float bust = PathLength(b.path) * scale, under = PathLength(u.path) * scale;
            d.text = F(bust - under) + " cm";
            c.text = bust >= under ? Cup(under, bust) : "Check levels";
        }

        void PickPoint(int index)
        {
            Result r = Current();
            if (r == null || r.path == null)
                return;
            int n = r.path.Length - (Closed(r.path) ? 1 : 0);
            pointIndex = Mathf.Clamp(index, 0, n - 1);
            editLabel = r.label;
            Vector3 v = Local(r.path[pointIndex]) * scale;
            coordText[0] = v.x.ToString("0.00", Inv);
            coordText[1] = v.y.ToString("0.00", Inv);
            coordText[2] = v.z.ToString("0.00", Inv);
        }

        void SetCustom(Vector3[] world)
        {
            Result r = Current();
            if (r == null || world == null)
                return;
            Vector3[] p = new Vector3[world.Length];
            for (int i = 0; i < p.Length; i++)
                p[i] = Local(world[i]);
            custom[r.label] = p;
            r.path = world;
            r.text = F(PathLength(world) * scale) + " cm [edited]";
            auto = false;
            UpdateCup();
            PickPoint(pointIndex);
        }

        void MovePoint(Vector3 v)
        {
            Result r = Current();
            if (r == null || r.path == null)
                return;
            Remember();
            Vector3[] p = (Vector3[])r.path.Clone();
            bool closed = Closed(p);
            p[pointIndex] = v;
            if (closed && pointIndex == 0)
                p[p.Length - 1] = v;
            SetCustom(p);
        }

        void AddPoint()
        {
            Result r = Current();
            if (r == null || r.path == null)
                return;
            Remember();
            Vector3[] old = r.path;
            int i = Mathf.Min(pointIndex, old.Length - 2);
            List<Vector3> p = new List<Vector3>(old);
            p.Insert(i + 1, (old[i] + old[i + 1]) * .5f);
            pointIndex = i + 1;
            SetCustom(p.ToArray());
        }

        void RemovePoint()
        {
            Result r = Current();
            if (r == null || r.path == null)
                return;
            bool closed = Closed(r.path);
            int n = r.path.Length - (closed ? 1 : 0);
            if (n <= (closed ? 3 : 2))
                return;
            Remember();
            List<Vector3> p = new List<Vector3>(r.path);
            if (closed)
                p.RemoveAt(p.Count - 1);
            p.RemoveAt(pointIndex);
            if (closed)
                p.Add(p[0]);
            pointIndex = Mathf.Min(pointIndex, p.Count - (closed ? 2 : 1));
            SetCustom(p.ToArray());
        }

        void ResetCurrent()
        {
            Result r = Current();
            if (r != null)
            {
                custom.Remove(r.label);
                undoPaths.Remove(r.label);
                editLabel = "";
                measure = true;
            }
        }

        void ShiftPoint(int axis, float cm)
        {
            Result r = Current();
            if (r == null || r.path == null)
                return;
            Vector3 v = Local(r.path[pointIndex]);
            v[axis] += cm / scale;
            MovePoint(World(v));
        }

        void ApplyPoint()
        {
            float[] n = new float[3];
            for (int i = 0; i < 3; i++) if (!float.TryParse(coordText[i].Replace(',', '.'), NumberStyles.Float, Inv, out n[i]) || float.IsNaN(n[i]) || float.IsInfinity(n[i]) || Mathf.Abs(n[i]) > 100000f)
            {
                status = "Invalid coordinate";
                return;
            }
            MovePoint(World(new Vector3(n[0], n[1], n[2]) / scale));
        }

        int TapeIndex(string label)
        {
            return label == "Bust circumference" ? 0 : label == "Underbust circumference" ? 1 : label == "Waist circumference" ? 2 : label == "Hip circumference" ? 3 :-1;
        }

        static Vector3 Pivot(Vector3[] p)
        {
            Vector3 lo = p[0], hi = p[0];
            for (int i = 1; i < p.Length; i++)
            {
                lo = Vector3.Min(lo, p[i]);
                hi = Vector3.Max(hi, p[i]);
            }
            return (lo + hi) * .5f;
        }

        void Remember()
        {
            Result r = Current();
            if (r == null || r.path == null)
                return;
            Vector3[] p = new Vector3[r.path.Length];
            for (int i = 0; i < p.Length; i++)
                p[i] = Local(r.path[i]);
            undoPaths[r.label] = p;
        }

        void Undo()
        {
            Result r = Current();
            Vector3[] p;
            if (r == null || !undoPaths.TryGetValue(r.label, out p))
                return;
            Remember();
            Vector3[] w = new Vector3[p.Length];
            for (int i = 0; i < w.Length; i++)
                w[i] = World(p[i]);
            SetCustom(w);
        }

        void TransformTape(int kind, int axis, float amount)
        {
            Result r = Current();
            if (r == null || r.path == null || r.path.Length < 2)
                return;
            Remember();
            Vector3[] p = (Vector3[])r.path.Clone();
            Vector3 c = Local(Pivot(p));
            Vector3 e = Vector3.zero;
            if (axis >= 0)
                e[axis] = 1;
            Quaternion q = kind == 2 ? Quaternion.AngleAxis(amount, e) : Quaternion.identity;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 v = Local(p[i]);
                if (kind == 0)
                    v += e * (amount / scale);
                else if (kind == 1)
                {
                    Vector3 d = v - c;
                    float f = Mathf.Max(.05f, 1f + amount / 100f);
                    if (axis < 0)
                        d *= f;
                    else
                        d[axis] *= f;
                    v = c + d;
                }
                else
                    v = c + q * (v - c);
                p[i] = World(v);
            }
            SetCustom(p);
        }

        void TapeButtons(string title, int kind, int axis, float step)
        {
            GUILayout.Label(title, GUILayout.Width(75));
            if (GUILayout.Button("−", GUILayout.Width(28)))
                TransformTape(kind, axis,-step);
            if (GUILayout.Button("+", GUILayout.Width(28)))
                TransformTape(kind, axis, step);
        }

        void Editor()
        {
            Result r = Current();
            if (r == null || r.path == null || r.path.Length < 2)
            {
                GUILayout.Label("Select a measurement with a tape.");
                return;
            }
            if (editLabel != r.label || pointIndex >= r.path.Length - (Closed(r.path) ? 1 : 0))
                PickPoint(0);
            GUILayout.Label(r.label + ": " + r.text);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Whole tape"))
            {
                dragWhole = true;
                editMode = "Whole tape";
            }
            if (GUILayout.Button("Points"))
            {
                dragWhole = false;
                editMode = "Points";
            }
            GUILayout.Label(editMode, GUILayout.Width(85));
            if (GUILayout.Button("Undo"))
                Undo();
            if (GUILayout.Button("Auto contour"))
                ResetCurrent();
            GUILayout.EndHorizontal();
            sceneEdit = GUILayout.Toggle(sceneEdit, "Drag in scene (line / point)");
            if (dragWhole)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Step, cm: " + F(stepCm), GUILayout.Width(100));
                RawSlider("stepCm", stepCm, .1f, 10f, delegate (float v)
                {
                    stepCm = Mathf.Round(v * 10) / 10;
                });
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                TapeButtons("Move X", 0, 0, stepCm);
                TapeButtons("Move Y", 0, 1, stepCm);
                TapeButtons("Move Z", 0, 2, stepCm);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Shape step, %: " + F(stepPct), GUILayout.Width(135));
                RawSlider("stepPct", stepPct, 1, 25, delegate (float v)
                {
                    stepPct = Mathf.Round(v);
                });
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                TapeButtons("Whole tape", 1,-1, stepPct);
                TapeButtons("Width X", 1, 0, stepPct);
                TapeButtons("Depth Z", 1, 2, stepPct);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                TapeButtons("Height Y", 1, 1, stepPct);
                GUILayout.Label("- shrink / + expand");
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Rotate step: " + F(stepDeg), GUILayout.Width(135));
                RawSlider("stepDeg", stepDeg, 1, 30, delegate (float v)
                {
                    stepDeg = Mathf.Round(v);
                });
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                TapeButtons("Rotate X", 2, 0, stepDeg);
                TapeButtons("Rotate Y", 2, 1, stepDeg);
                TapeButtons("Rotate Z", 2, 2, stepDeg);
                GUILayout.EndHorizontal();
            }
            else
            {
                int count = r.path.Length - (Closed(r.path) ? 1 : 0);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("<", GUILayout.Width(35)))
                    PickPoint((pointIndex + count - 1) % count);
                GUILayout.Label("Point " + (pointIndex + 1) + " / " + count);
                if (GUILayout.Button(">", GUILayout.Width(35)))
                    PickPoint((pointIndex + 1) % count);
                if (GUILayout.Button("Insert"))
                    AddPoint();
                if (GUILayout.Button("Delete"))
                    RemovePoint();
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                string[] names =
                {
                    "X", "Y", "Z"
                };
                for (int i = 0; i < 3; i++)
                {
                    GUILayout.Label(names[i], GUILayout.Width(14));
                    if (GUILayout.Button("−", GUILayout.Width(23)))
                        ShiftPoint(i,-stepCm);
                    coordText[i] = GUILayout.TextField(coordText[i], GUILayout.Width(60));
                    if (GUILayout.Button("+", GUILayout.Width(23)))
                        ShiftPoint(i, stepCm);
                }
                if (GUILayout.Button("Apply"))
                    ApplyPoint();
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("Edited contour: 3D length; no body collision checks.");
        }

        void Dist(string l, Transform a, Transform b)
        {
            if (a != null && b != null) Add(l, Vector3.Distance(a.position, b.position) * scale, new[]
            {
                a.position, b.position
            });
        }

        void Chain(string l, Transform a, Transform b, Transform c)
        {
            if (a != null && b != null && c != null) Add(l, (Vector3.Distance(a.position, b.position) + Vector3.Distance(b.position, c.position)) * scale, new[]
            {
                a.position, b.position, c.position
            });
        }

        static string Cup(float under, float bust)
        {
            float d = bust - under;
            int band = (int)(Math.Round(under / 5f, MidpointRounding.AwayFromZero) * 5);
            if (d < 10)
                return band + " / below AA";
            if (d <= 12)
                return band + "AA";
            int i = (int)Math.Ceiling((d - 12) / 2f) - 1;
            if (i < 0)
                i = 0;
            if (i > 7)
                return band + " / above H (custom fit)";
            return band.ToString() + "ABCDEFGH"[i];
        }

        void HideLine()
        {
        }

        Camera OverlayCamera()
        {
            Camera c = Camera.main;
            if (c != null && c.isActiveAndEnabled && c.targetTexture == null)
                return c;
            Camera best = null;
            float area = 0;
            foreach (Camera k in Camera.allCameras)
            {
                if (k == null || !k.isActiveAndEnabled || k.targetTexture != null || k.cullingMask == 0)
                    continue;
                float size = k.pixelRect.width * k.pixelRect.height;
                if (best == null || size > area)
                {
                    best = k;
                    area = size;
                }
            }
            return best;
        }

        void ShowLine()
        {
        }

        // Overlay is redrawn from the selected result every repaint.
        void Stroke(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < .01f)
                return;
            Matrix4x4 old = GUI.matrix;
            Color prev = GUI.color;
            try
            {
                GUI.color = color;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
                GUI.DrawTexture(new Rect(a.x, a.y - width * .5f, len, width), overlayPixel);
            }
            finally
            {
                GUI.matrix = old;
                GUI.color = prev;
            }
        }

        void DrawOverlay()
        {
            if (Event.current.type != EventType.Repaint || !showLine || lineIndex < 0 || lineIndex >= results.Count || target == null)
                return;
            Vector3[] path = results[lineIndex].path;
            if (path == null || path.Length < 2)
                return;
            Camera cam = OverlayCamera();
            if (cam == null)
                return;
            if (overlayPixel == null)
            {
                overlayPixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                overlayPixel.SetPixel(0, 0, Color.white);
                overlayPixel.Apply();
            }
            for (int i = 1; i < path.Length; i++)
            {
                Vector3 a = cam.WorldToScreenPoint(path[i - 1]), b = cam.WorldToScreenPoint(path[i]);
                if (a.z <= cam.nearClipPlane || b.z <= cam.nearClipPlane)
                    continue;
                Vector2 p = new Vector2(a.x, Screen.height - a.y), q = new Vector2(b.x, Screen.height - b.y);
                Stroke(p, q, 6f, new Color(0, 0, 0, .9f));
                Stroke(p, q, 3f, new Color(.12f, 1f, .15f, 1f));
            }
            if (showTicks)
            {
                float cumulative = 0;
                int tick = 1;
                for (int i = 1; i < path.Length && tick <= 2000; i++)
                {
                    float len = Vector3.Distance(path[i - 1], path[i]) * scale;
                    if (len < .00001f)
                        continue;
                    Vector3 a = cam.WorldToScreenPoint(path[i - 1]), b = cam.WorldToScreenPoint(path[i]);
                    Vector2 tangent = new Vector2(b.x - a.x, a.y - b.y);
                    Vector2 normal = new Vector2(-tangent.y, tangent.x).normalized;
                    while (tick <= 2000 && tick <= cumulative + len + 0.00001f)
                    {
                        float f = Mathf.Clamp01((tick - cumulative) / len);
                        Vector3 p = cam.WorldToScreenPoint(Vector3.Lerp(path[i - 1], path[i], f));
                        if (p.z > cam.nearClipPlane)
                        {
                            Vector2 q = new Vector2(p.x, Screen.height - p.y);
                            float size = tick % 10 == 0 ? 10 : tick % 5 == 0 ? 7 : 4;
                            Stroke(q - normal * size * .5f, q + normal * size * .5f, 1.5f, Color.white);
                        }
                        tick++;
                    }
                    cumulative += len;
                }
            }
            if (editPanel && !dragWhole)
            {
                int n = path.Length - (Closed(path) ? 1 : 0);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = cam.WorldToScreenPoint(path[i]);
                    if (p.z <= cam.nearClipPlane)
                        continue;
                    Color old = GUI.color;
                    GUI.color = i == pointIndex ? Color.yellow : new Color(.9f, .9f, .9f, .75f);
                    float w = i == pointIndex ? 10 : 4;
                    GUI.DrawTexture(new Rect(p.x - w / 2, Screen.height - p.y - w / 2, w, w), overlayPixel);
                    GUI.color = old;
                }
            }
        }

        string OverlayStatus()
        {
            Camera c = OverlayCamera();
            int count = lineIndex >= 0 && lineIndex < results.Count && results[lineIndex].path != null ? results[lineIndex].path.Length : 0;
            return "Overlay camera: " + (c == null ? "NONE" : c.name) + "; path vertices: " + count + "; line enabled: " + showLine + "; camera hooks: " + cameraHooks + "; raw input controls: " + rawControls.Count + "; scene edit: " + sceneEdit + "; lock camera: " + lockCamera + "; custom paths: " + custom.Count + "; tick spacing 1cm, cap 2000; selected length cm: " + (Current() == null ? "—" : F(PathLength(Current().path) * scale));
        }

        void OnGUI()
        {
            if (!open)
                return;
            window.width = 600;
            window.height = Mathf.Min(730, Screen.height);
            window.x = Mathf.Clamp(window.x, 0, Mathf.Max(0, Screen.width - window.width));
            window.y = Mathf.Clamp(window.y, 0, Mathf.Max(0, Screen.height - window.height));
            DrawOverlay();
            if (Event.current.type == EventType.Repaint)
                rawControls.Clear();
            window = GUI.Window(18623014, window, Draw, "KKS Virtual Tailor 1.0.0 — " + toggleShortcut.Value);
        }

        void Draw(int id)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Measure", GUILayout.Height(28)))
                measure = true;
            if (GUILayout.Button("Log diagnostics"))
            {
                Logger.LogInfo(details + "\n" + OverlayStatus() + "\n" + Report());
                status = "Diagnostics written to LogOutput.log";
            }
            if (GUILayout.Button(helpOpen ? "Back" : "Help", GUILayout.Width(65)))
            {
                helpOpen = !helpOpen;
                activeSlider = null;
                if (helpOpen)
                    sceneEdit = false;
            }
            if (GUILayout.Button("Close", GUILayout.Width(85)))
            {
                open = false;
                CancelInput();
                HideLine();
            }
            GUILayout.EndHorizontal();
            if (helpOpen)
            {
                DrawHelp();
                return;
            }
            GUILayout.Label(status);
            GUILayout.BeginHorizontal();
            GUI.enabled = custom.Count == 0;
            auto = GUILayout.Toggle(auto, "Auto refresh 1s");
            GUI.enabled = true;
            bool v = GUILayout.Toggle(showLine, "Tape");
            if (v != showLine)
            {
                showLine = v;
                ShowLine();
            }
            showTicks = GUILayout.Toggle(showTicks, "1 cm ticks");
            lockCamera = GUILayout.Toggle(lockCamera, "Lock camera");
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("cm / Unity unit", GUILayout.Width(110));
            scaleText = GUILayout.TextField(scaleText, GUILayout.Width(125));
            if (GUILayout.Button("Apply"))
            {
                float f;
                if (float.TryParse(scaleText.Replace(',', '.'), NumberStyles.Float, Inv, out f) && f >= .001f && f <= 100000f)
                {
                    scale = f;
                    measure = true;
                }
                else
                    status = "Invalid scale";
            }
            if (GUILayout.Button("Reset"))
            {
                scale = DefaultScale;
                scaleText = scale.ToString(Inv);
                measure = true;
            }
            GUILayout.EndHorizontal();
            bool m = GUILayout.Toggle(manual, "Manual section levels");
            if (m != manual)
            {
                manual = m;
                measure = true;
            }
            if (manual)
            {
                Level("Bust", ref bustLevel,-.5f, 1.15f, 0);
                Level("Underbust", ref underLevel,-.5f, 1.15f, 1);
                Level("Waist", ref waistLevel,-.5f, .95f, 2);
                Level("Hips", ref hipLevel,-.65f, .5f, 3);
            }
            else
                GUILayout.Label("Levels: " + F(bustLevel * 100) + " / " + F(underLevel * 100) + " / " + F(waistLevel * 100) + " / " + F(hipLevel * 100) + " % of hip-to-neck height");
            GUILayout.BeginHorizontal();
            editPanel = GUILayout.Toggle(editPanel, "Edit selected tape");
            if (GUILayout.Button("Reset all edits"))
            {
                custom.Clear();
                undoPaths.Clear();
                editLabel = "";
                measure = true;
            }
            GUILayout.EndHorizontal();
            if (editPanel)
                Editor();
            else
                sceneEdit = false;
            scroll = GUILayout.BeginScrollView(scroll);
            for (int i = 0; i < results.Count; i++)
            {
                Result r = results[i];
                GUILayout.BeginHorizontal();
                if (GUILayout.Button((i == lineIndex ? "> " : "  ") + r.label, GUILayout.Width(Mathf.Max(150, window.width * .54f))))
                {
                    lineIndex = i;
                    editLabel = "";
                    pointIndex = 0;
                    ShowLine();
                }
                GUILayout.Label(r.text);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label(details);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy measurements"))
                GUIUtility.systemCopyBuffer = Report();
            if (GUILayout.Button("Export TXT")) try
            {
                string dir = Path.Combine(Paths.BepInExRootPath, "VirtualTailor");
                Directory.CreateDirectory(dir);
                string p = Path.Combine(dir, "measurements_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
                File.WriteAllText(p, Report() + "\n" + details);
                status = "Saved: " + p;
            }
            catch (Exception e)
            {
                status = e.Message;
            }
            GUILayout.EndHorizontal();
            // Header is moved by raw mouse polling, independent of IMGUI hotControl.
        }

        void DrawHelp()
        {
            helpScroll = GUILayout.BeginScrollView(helpScroll);
            GUILayout.Space(6);
            GUILayout.Label("Quick start");
            GUILayout.Label("Select exactly one character in the Workspace. Use a neutral standing pose with arms away from the torso. Press Ctrl + NumPad 3 to open/close the window (configurable). Click Measure and select a result to display its tape.");
            GUILayout.Space(6);
            GUILayout.Label("Automatic measurements");
            GUILayout.Label("The four circumference tapes use convex hulls of mesh sections. Auto levels are experimental: inspect each tape from multiple angles. Manual section levels rebuild the selected section. Changing its level discards its manual edits.");
            GUILayout.Space(6);
            GUILayout.Label("Edit the tape");
            GUILayout.Label("Enable Edit selected tape. Whole tape moves, rotates or scales the complete contour. X is lateral, Y vertical, Z depth in character coordinates. Set the step, then use - and +. Rotation and translation preserve length; scaling changes length.");
            GUILayout.Space(6);
            GUILayout.Label("Scene dragging and points");
            GUILayout.Label("Enable Drag in scene. In Whole tape mode, drag a green segment; in Points mode, drag a point. Dragging follows the camera plane. Use axis buttons for depth. Points can be inserted or deleted; coordinate fields are in cm relative to the hip origin. Undo toggles the last two states. Auto contour restores the selected measurement; Reset all edits clears every manual contour.");
            GUILayout.Space(6);
            GUILayout.Label("Scale and accuracy");
            GUILayout.Label("The scale is cm per Unity unit (default 103.092781). Calibrate against a known distance. Ticks are spaced by 1 cm of calculated 3D path length (max 2000). The overlay is drawn on top, not depth-tested. Auto width/depth values do not reflect manual tape edits. Edited tapes can intersect or float outside the mesh; no collision or automatic tightening.");
            GUILayout.Space(6);
            GUILayout.Label("Bra size estimate");
            GUILayout.Label("EU estimate uses bust minus underbust and a rounded band. It is an approximate table, not a fitting recommendation or a cup geometry calculation. Verify both tapes. Out-of-range values are reported rather than extrapolated.");
            GUILayout.Space(6);
            GUILayout.Label("Refresh and persistence");
            GUILayout.Label("Measure uses the current pose and CPU-baked mesh. Auto refresh runs about once per second when eligible and is disabled by manual contours. Edits are session-only, reset on selection change, and do not automatically follow pose or proportion changes. Re-measure after changes. Export TXT saves to BepInEx/VirtualTailor.");
            GUILayout.Space(6);
            GUILayout.Label("Input and compatibility");
            GUILayout.Label("Close the window when not measuring, particularly during Timeline playback. Camera and guide input are guarded while interacting with the window; Lock camera is a fallback. Disable scene dragging for normal object manipulation. Camera-related mods may conflict. The optional LegacyCameraGuard config restores broad camera hooks if narrow input hooks are insufficient (restart required). If needed, exit Studio and rename KKSVirtualTailor.dll to KKSVirtualTailor.dll.disabled.");
            GUILayout.Space(6);
            GUILayout.Label("Troubleshooting");
            GUILayout.Label("If no tape appears, enable Tape, select a measurement with a path, and click Measure. Log diagnostics writes details to BepInEx/LogOutput.log. Check logs and exports for private names or paths before sharing. See README.md for installation, limitations and removal.");
            GUILayout.EndScrollView();
        }

        void Level(string label, ref float level, float lo, float hi, int index)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(100));
            RawSlider(label, level, lo, hi, delegate (float n)
            {
                SetLevel(index, n);
            });
            GUILayout.Label(F(level * 100) + "%", GUILayout.Width(65));
            GUILayout.EndHorizontal();
        }

        void SetLevel(int index, float n)
        {
            float old = index == 0 ? bustLevel : index == 1 ? underLevel : index == 2 ? waistLevel : hipLevel;
            if (Mathf.Abs(n - old) <= .0001f)
                return;
            if (index == 0)
                bustLevel = n;
            else if (index == 1)
                underLevel = n;
            else if (index == 2)
                waistLevel = n;
            else
                hipLevel = n;
            string[] names =
            {
                "Bust circumference", "Underbust circumference", "Waist circumference", "Hip circumference"
            };
            custom.Remove(names[index]);
            undoPaths.Remove(names[index]);
            editLabel = "";
            measure = true;
        }

        string Report()
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.AppendLine("KKS Virtual Tailor 1.0.0 / current pose / cm per Unity unit: " + scale.ToString(Inv));
            foreach (Result r in results)
                b.AppendLine(r.label + ": " + r.text);
            return b.ToString();
        }
    }
}
