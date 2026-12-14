using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

/*
 * Univers visuels des trois exercices :
 *   0 = L'étang des lotus      (tapotement de l'index, 15 fois)
 *   1 = La fleur qui respire   (ouvrir / fermer la main, 10 fois)
 *   2 = La nuit des lucioles   (opposition du pouce, 4 doigts)
 *
 * Ce script se crée tout seul au lancement de la scène : rien à ajouter à la main.
 * appCom.cs l'appelle quand le serveur Python envoie startFTT, shine, startHOC, etc.
 *
 * Démo sans gants ni serveur (dans la fenêtre Game, en mode Play) :
 *   F1 / F2 / F3 = ouvrir un univers     Espace = une répétition
 *   F4 = terminer (« Magnifique ! »)      D = démo automatique (marche / arrêt)
 */
public class ExerciseWorlds : MonoBehaviour
{
    static ExerciseWorlds I;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (I != null) return;
        I = new GameObject("ExerciseWorlds").AddComponent<ExerciseWorlds>();
    }

    /* ---------- appelé par appCom.cs ---------- */
    public static void Show(int w) { if (I) I.ShowWorld(w, false); }
    public static void Tap() { if (I && I.world == 0) I.AddRep(1); }
    public static void SetCount(int n) { if (I && I.world == 1) while (I.count < n && !I.bravo) I.AddRep(-1); }
    public static void Shine(string finger)
    {
        if (!I) return;
        if (I.world != 2) I.ShowWorld(2, false);
        I.SetTarget(System.Array.IndexOf(FINGERS, finger));
    }
    public static void Finish(int w) { if (I && I.world == w) I.FinishWorld(); }

    /* ---------- réglages ---------- */
    [Tooltip("Cache la balle, la barre, la sphère et le score d'origine quand un univers est affiché")]
    public bool hideOldVisuals = true;

    static readonly string[] FINGERS = { "Thumb", "Index", "Middle", "Ring", "Pinky" };
    static readonly string[] NAMES = { "L'étang des lotus", "La fleur qui respire", "La nuit des lucioles" };
    static readonly int[] GOALS = { 15, 10, 4 };
    static readonly string[] CHEERS = { "Bravo !", "Super !", "Magnifique !", "Continue comme ça !", "Très joli !", "Parfait !" };
    static readonly string[] OLD = { "fallingSphere", "referenceBar", "growingSphere", "scoreDisplay" };
    static readonly float[] NOTES = { 523.25f, 587.33f, 659.25f, 783.99f, 880f, 1046.5f, 1174.66f, 1318.5f };

    static Color H(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }
    static readonly Color GOLD = H("#FFD36E"), BUD = H("#E9B3C8"), DUSK = H("#5A2A4A"), DAWN = H("#FFE2EA");

    /* ---------- état ---------- */
    int world = -1, count, goal, target = -1, lit;
    bool demo, auto, bravo, closedFlag, saved, oldFog;
    float autoT, hideT = -1, cheerT, time, pulse, open = 1, openRef = -1;
    Camera cam;
    CameraClearFlags oldFlags; Color oldBg, oldAmbient; UnityEngine.Rendering.AmbientMode oldAmbientMode;
    Transform root, hud, wrist;
    readonly Transform[] tips = new Transform[5];
    TextMeshPro titleText, countText, cheerText;
    Texture2D glowTex; Material glowBase; Mesh ringMesh;
    AudioSource audioSrc;
    readonly Dictionary<int, AudioClip> clips = new Dictionary<int, AudioClip>();
    readonly List<Transform> billboards = new List<Transform>();
    readonly List<Fx> fx = new List<Fx>();

    class Fx
    {
        public float t, dur; public bool keep; public Transform tr; public Vector3 a, b, c; public Material m;
        public System.Action<Fx, float> step;
    }

    /* ================================================================== */
    void Awake()
    {
        glowTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                float a = Mathf.Clamp01(1 - d);
                glowTex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
        glowTex.Apply();
        var sh = Shader.Find("Legacy Shaders/Particles/Additive");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        glowBase = new Material(sh) { mainTexture = glowTex };
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 0;
    }

    /* ---------- petits outils ---------- */
    Material Mat(Color c, float gloss = .35f, Color? emis = null)
    {
        var m = new Material(Shader.Find("Standard")) { color = c };
        m.SetFloat("_Glossiness", gloss);
        if (emis.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emis.Value); }
        return m;
    }
    static void SetGlow(Material m, Color c)
    {
        if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(c.r * .6f, c.g * .6f, c.b * .6f, c.a));
        else m.color = c;
    }
    GameObject Prim(PrimitiveType p, Transform parent, Vector3 pos, Vector3 scale, Material m)
    {
        var g = GameObject.CreatePrimitive(p);
        var col = g.GetComponent<Collider>();
        if (col) Destroy(col);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        return g;
    }
    Transform Group(Transform parent, Vector3 pos, string n = "g")
    {
        var t = new GameObject(n).transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        return t;
    }
    Transform GlowQuad(Transform parent, Vector3 pos, float size, Color c)
    {
        var m = new Material(glowBase);
        SetGlow(m, c);
        var g = Prim(PrimitiveType.Quad, parent, pos, Vector3.one * size, m);
        g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        billboards.Add(g.transform);
        return g.transform;
    }
    TextMeshPro Txt(Transform parent, Vector3 pos, float size, Color c)
    {
        var g = new GameObject("texte");
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        var t = g.AddComponent<TextMeshPro>();
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = c;
#if UNITY_6000_0_OR_NEWER
        t.textWrappingMode = TextWrappingModes.NoWrap;
#else
        t.enableWordWrapping = false;
#endif
        t.rectTransform.sizeDelta = new Vector2(1.2f, .2f);
        t.outlineWidth = .25f;
        t.outlineColor = new Color32(58, 31, 43, 255);
        return t;
    }
    Mesh Ring()
    {
        if (ringMesh) return ringMesh;
        int n = 48;
        var v = new Vector3[n * 2];
        var tri = new int[n * 6];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2 / n;
            v[i * 2] = new Vector3(Mathf.Cos(a) * .88f, 0, Mathf.Sin(a) * .88f);
            v[i * 2 + 1] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            int j = (i + 1) % n, o = i * 6;
            tri[o] = i * 2; tri[o + 1] = j * 2; tri[o + 2] = i * 2 + 1;
            tri[o + 3] = i * 2 + 1; tri[o + 4] = j * 2; tri[o + 5] = j * 2 + 1;
        }
        ringMesh = new Mesh { vertices = v, triangles = tri };
        ringMesh.RecalculateNormals();
        return ringMesh;
    }

    /* ---------- son : notes douces générées ---------- */
    AudioClip Clip(int k)
    {
        k = ((k % NOTES.Length) + NOTES.Length) % NOTES.Length;
        if (clips.TryGetValue(k, out var c)) return c;
        int sr = 44100, n = (int)(sr * 1.4f);
        var d = new float[n];
        float f = NOTES[k];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Min(1, t * 100) * Mathf.Exp(-t * 4f);
            d[i] = env * (.7f * Mathf.Sin(2 * Mathf.PI * f * t) + .2f * Mathf.Sin(4 * Mathf.PI * f * t) * Mathf.Exp(-t * 6));
        }
        c = AudioClip.Create("note" + k, n, 1, sr, false);
        c.SetData(d, 0);
        clips[k] = c;
        return c;
    }
    void Play(int k, float vol = .5f) { audioSrc.PlayOneShot(Clip(k), vol); }
    IEnumerator Arp()
    {
        foreach (int k in new[] { 0, 2, 4, 7 }) { Play(k, .45f); yield return new WaitForSeconds(.16f); }
    }

    /* ---------- main du patient ---------- */
    void FindHand()
    {
        wrist = null;
        for (int i = 0; i < 5; i++) tips[i] = null;
        GameObject h = null;
        foreach (var n in new[] { "Manus-Hand-Left", "Manus-Hand-Right" })
        {
            var g = GameObject.Find(n);
            if (g != null && g.activeInHierarchy) { h = g; break; }
        }
        if (h == null) return;
        foreach (var t in h.GetComponentsInChildren<Transform>())
        {
            string n = t.name.ToLower();
            for (int i = 0; i < 5; i++) if (n.StartsWith(FINGERS[i].ToLower() + "_tip")) tips[i] = t;
            if (n == "hand_l" || n == "hand_r") wrist = t;
        }
    }
    float HandOpen()
    {
        if (!wrist || !tips[1]) return 1;
        float d = 0; int k = 0;
        for (int i = 1; i < 5; i++) if (tips[i]) { d += Vector3.Distance(tips[i].position, wrist.position); k++; }
        d /= Mathf.Max(1, k);
        if (openRef < 0 || d > openRef) openRef = d; // calibration : la main commence ouverte
        return Mathf.Clamp01((d / openRef - .6f) / .4f);
    }

    /* ================================================================== */
    void ShowWorld(int w, bool fromDemo)
    {
        Clear();
        cam = Camera.main;
        FindHand();
        demo = fromDemo; world = w; count = 0; goal = GOALS[w]; target = -1; lit = 0;
        bravo = false; hideT = -1; openRef = -1; open = 1; pulse = 0; closedFlag = false;

        Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : Vector3.forward;
        fwd = fwd.sqrMagnitude < .01f ? Vector3.forward : fwd.normalized;
        Vector3 basePos = tips[1] ? tips[1].position : new Vector3(-.2f, -.05f, .1f);
        if (w != 0 && wrist) basePos = (wrist.position + basePos) * .5f;
        var floor = GameObject.Find("floor");
        float floorY = floor ? floor.transform.position.y + .002f : basePos.y - .05f;
        float minTip = float.MaxValue;
        foreach (var t in tips) if (t) minTip = Mathf.Min(minTip, t.position.y);
        if (minTip < float.MaxValue) floorY = Mathf.Min(floorY, minTip - .015f);

        root = new GameObject("Univers - " + NAMES[w]).transform;
        root.SetPositionAndRotation(new Vector3(basePos.x, floorY, basePos.z), Quaternion.LookRotation(fwd, Vector3.up));
        SaveCamera();
        if (w == 0) BuildPond(); else if (w == 1) BuildFlower(); else BuildNight();
        BuildHud(fwd);
        UpdateHud();
        Cheer(NAMES[w]);
    }

    void Clear()
    {
        StopAllCoroutines();
        if (root) Destroy(root.gameObject);
        if (hud) Destroy(hud.gameObject);
        billboards.Clear();
        fx.Clear();
        world = -1;
        RestoreCamera();
    }

    void SaveCamera()
    {
        if (saved) return;
        oldFog = RenderSettings.fog; oldAmbient = RenderSettings.ambientLight; oldAmbientMode = RenderSettings.ambientMode;
        if (cam) { oldFlags = cam.clearFlags; oldBg = cam.backgroundColor; }
        saved = true;
    }
    void SetSky(Color c, float fogEnd)
    {
        if (cam) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = c; }
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = c;
        RenderSettings.fogStartDistance = fogEnd * .45f;
        RenderSettings.fogEndDistance = fogEnd;
    }
    void RestoreCamera()
    {
        if (!saved) return;
        if (cam) { cam.clearFlags = oldFlags; cam.backgroundColor = oldBg; }
        RenderSettings.fog = oldFog; RenderSettings.ambientMode = oldAmbientMode; RenderSettings.ambientLight = oldAmbient;
        saved = false;
    }

    /* ---------- texte flottant (lisible dans le casque) ---------- */
    void BuildHud(Vector3 fwd)
    {
        hud = new GameObject("Univers - textes").transform;
        Vector3 p = cam ? cam.transform.position + fwd * .8f + Vector3.up * .16f : root.position + Vector3.up * .3f;
        hud.SetPositionAndRotation(p, Quaternion.LookRotation(fwd, Vector3.up));
        titleText = Txt(hud, new Vector3(0, .06f, 0), .3f, Color.white);
        countText = Txt(hud, Vector3.zero, .5f, GOLD);
        cheerText = Txt(hud, new Vector3(0, -.1f, 0), .42f, Color.white);
    }
    void UpdateHud()
    {
        if (titleText) titleText.text = NAMES[world];
        if (countText) countText.text = count + " / " + goal;
    }
    void Cheer(string s)
    {
        if (!cheerText) return;
        cheerText.text = s;
        cheerT = 1.4f;
    }

    /* ---------- répétitions ---------- */
    void AddRep(int finger)
    {
        if (world < 0 || bravo) return;
        count++;
        if (world == 0) PondRep(); else if (world == 1) FlowerRep(); else NightRep(finger);
        Play(world == 2 ? finger + 1 : count + (world == 1 ? 2 : 0));
        UpdateHud();
        int left = goal - count;
        if (left <= 0) Bravo();
        else Cheer(left <= 3 ? "Encore " + left + " !" : CHEERS[count % CHEERS.Length]);
    }
    void SetTarget(int f)
    {
        if (f < 1) return;
        if (target > 0 && f != target) AddRep(target);
        target = f;
    }
    void FinishWorld()
    {
        if (world == 2 && target > 0 && !bravo) AddRep(target);
        target = -1;
        if (!bravo) Bravo();
        hideT = 3.5f;
    }
    void Bravo()
    {
        bravo = true;
        if (cheerText) { cheerText.text = "Magnifique !"; cheerT = 1e6f; }
        StartCoroutine(Arp());
        if (!cam) return;
        Color[] pc = { H("#F6A8C4"), GOLD, H("#F08CB0"), Color.white, H("#D4558A") };
        Vector3 c0 = cam.transform.position + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * .7f;
        for (int i = 0; i < 40; i++)
        {
            var p = Prim(PrimitiveType.Sphere, root, Vector3.zero, new Vector3(.012f, .002f, .018f), Mat(pc[i % 5], .4f, pc[i % 5] * .2f)).transform;
            Vector3 s = c0 + new Vector3(Random.Range(-.45f, .45f), Random.Range(.35f, .6f), Random.Range(-.2f, .3f));
            p.position = s;
            Vector3 spin = Random.insideUnitSphere * 400f;
            fx.Add(new Fx
            {
                t = -Random.value * .6f, dur = 3.2f, tr = p, a = s,
                step = (f, k) =>
                {
                    f.tr.position = f.a + new Vector3(Mathf.Sin(k * 9 + f.a.x * 20) * .04f, -k * .75f, 0);
                    f.tr.rotation = Quaternion.Euler(spin * k);
                }
            });
        }
    }

    /* ================= Univers 0 : l'étang des lotus ================= */
    Transform pad;
    Transform[] lotus;

    void BuildPond()
    {
        SetSky(H("#FBEEF3"), 4f);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, -.001f, .3f), new Vector3(2.6f, .001f, 2.6f), Mat(H("#F3D6E1"), .1f));
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0, .3f), new Vector3(1.4f, .001f, 1.4f), Mat(H("#BFE0EA"), .92f));
        var padMat = Mat(H("#7FBF8E"), .3f);
        pad = Prim(PrimitiveType.Cylinder, root, new Vector3(0, .0015f, 0), new Vector3(.07f, .0008f, .07f), padMat).transform;
        float[,] deco = { { .35f, .6f, .06f }, { -.4f, .35f, .05f }, { .15f, .9f, .07f }, { -.25f, .85f, .05f }, { .5f, .25f, .04f } };
        for (int i = 0; i < 5; i++)
            Prim(PrimitiveType.Cylinder, root, new Vector3(deco[i, 0], .0012f, deco[i, 1]), new Vector3(deco[i, 2], .0006f, deco[i, 2]), padMat);
        lotus = new Transform[15];
        for (int i = 0; i < 15; i++)
        {
            float a = Mathf.Lerp(-1.25f, 1.25f, i / 14f) + (i % 2 == 0 ? .08f : -.08f);
            float r = .17f + (i % 3) * .1f;
            var l = BuildLotus(root, new Vector3(Mathf.Sin(a) * r * 1.3f, .002f, .06f + Mathf.Cos(a) * r));
            l.localScale = Vector3.zero;
            l.gameObject.SetActive(false);
            lotus[i] = l;
        }
    }
    Transform BuildLotus(Transform parent, Vector3 pos)
    {
        var l = Group(parent, pos, "lotus");
        var outer = Mat(H("#F6A8C4"), .4f, H("#3A0A1E"));
        var inner = Mat(H("#FDE3EC"), .4f);
        for (int r = 0; r < 2; r++)
            for (int i = 0; i < 8; i++)
            {
                var pv = Group(l, new Vector3(0, .004f + r * .003f, 0));
                pv.localRotation = Quaternion.Euler(0, i * 45f + r * 22.5f, 0);
                var hinge = Group(pv, Vector3.zero);
                hinge.localRotation = Quaternion.Euler(r == 0 ? -28f : -55f, 0, 0);
                Prim(PrimitiveType.Sphere, hinge, new Vector3(0, 0, .02f - r * .004f), new Vector3(.013f - r * .002f, .005f, .036f - r * .008f), r == 0 ? outer : inner);
            }
        Prim(PrimitiveType.Sphere, l, new Vector3(0, .01f, 0), Vector3.one * .011f, Mat(GOLD, .5f, H("#5A3A00")));
        Prim(PrimitiveType.Cylinder, l, Vector3.zero, new Vector3(.055f, .0006f, .055f), Mat(H("#8FCF9C"), .3f));
        return l;
    }
    void Ripple(Vector3 localPos, float delay)
    {
        var g = new GameObject("rond dans l'eau");
        g.transform.SetParent(root, false);
        g.transform.localPosition = localPos + Vector3.up * .002f;
        g.transform.localScale = Vector3.zero;
        g.AddComponent<MeshFilter>().sharedMesh = Ring();
        var m = new Material(Shader.Find("Sprites/Default")) { color = new Color(1, 1, 1, 0) };
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
        fx.Add(new Fx
        {
            t = -delay, dur = 2f, tr = g.transform, m = m,
            step = (f, k) =>
            {
                float s = .01f + k * .22f;
                f.tr.localScale = new Vector3(s, 1, s);
                f.m.color = new Color(1, 1, 1, .8f * (1 - k));
            }
        });
    }
    void PondRep()
    {
        Ripple(pad.localPosition, 0);
        Ripple(pad.localPosition, .25f);
        fx.Add(new Fx { dur = .3f, keep = true, tr = pad, step = (f, k) => f.tr.localPosition = new Vector3(0, .0015f - Mathf.Sin(k * Mathf.PI) * .004f, 0) });
        var l = lotus[(count - 1) % 15];
        l.gameObject.SetActive(true);
        l.localScale = Vector3.zero;
        fx.Add(new Fx
        {
            dur = 1.1f, keep = true, tr = l,
            step = (f, k) => f.tr.localScale = Vector3.one * (k >= 1 ? 1 : 1 - Mathf.Pow(2, -9 * k) * Mathf.Cos(k * 10))
        });
        for (int i = 0; i < 8; i++)
        {
            var q = GlowQuad(root, Vector3.zero, .015f, H("#FFE7A8"));
            Vector3 start = l.position + Vector3.up * .02f;
            q.position = start;
            fx.Add(new Fx
            {
                dur = 1.2f, tr = q, a = start, m = q.GetComponent<Renderer>().sharedMaterial,
                b = new Vector3(Random.Range(-.08f, .08f), Random.Range(.08f, .16f), Random.Range(-.08f, .08f)),
                step = (f, k) =>
                {
                    f.tr.position = f.a + f.b * k * 1.2f;
                    f.tr.localScale = Vector3.one * .015f * (1 - k * .7f);
                    SetGlow(f.m, new Color(1, .9f, .66f, 1 - k));
                }
            });
        }
    }

    /* ================= Univers 1 : la fleur qui respire ================= */
    Transform flowerHead, halo, sun;
    readonly List<Transform> hinges = new List<Transform>();
    Material[] budMats;
    static readonly Color[] WING = { H("#FFB3CF"), H("#FFD36E"), H("#C9A8FF"), H("#8FD3FF"), H("#FF9FA0") };

    void BuildFlower()
    {
        SetSky(DUSK, 5f);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, -.001f, .3f), new Vector3(3f, .001f, 3f), Mat(H("#F1D3DF"), .1f));
        var f = Group(root, new Vector3(0, 0, .38f), "fleur");
        var green = Mat(H("#7FBF8E"), .3f);
        Prim(PrimitiveType.Cylinder, f, new Vector3(0, .09f, 0), new Vector3(.009f, .09f, .009f), green);
        for (int s = -1; s <= 1; s += 2)
        {
            var lf = Prim(PrimitiveType.Sphere, f, new Vector3(s * .03f, .05f, 0), new Vector3(.05f, .006f, .02f), green);
            lf.transform.localRotation = Quaternion.Euler(0, 0, s * 25f);
        }
        flowerHead = Group(f, new Vector3(0, .2f, 0), "tête");
        flowerHead.localRotation = Quaternion.Euler(0, 180f, 0); // tournée vers le patient
        hinges.Clear();
        var pc = new[] { Mat(H("#F08CB0"), .45f, H("#300818")), Mat(H("#F6A8C4"), .45f, H("#300818")) };
        for (int r = 0; r < 2; r++)
            for (int i = 0; i < 10; i++)
            {
                var pv = Group(flowerHead, new Vector3(0, 0, r * .003f));
                pv.localRotation = Quaternion.Euler(0, 0, i * 36f + r * 18f);
                var h = Group(pv, Vector3.zero);
                hinges.Add(h);
                float L = r == 0 ? .055f : .04f;
                Prim(PrimitiveType.Sphere, h, new Vector3(0, L, 0), new Vector3(.022f - r * .004f, L, .006f), pc[r]);
            }
        Prim(PrimitiveType.Sphere, flowerHead, new Vector3(0, 0, .006f), new Vector3(.03f, .03f, .018f), Mat(GOLD, .5f, H("#7A4A00")));
        halo = GlowQuad(flowerHead, new Vector3(0, 0, .02f), .08f, H("#FFD9A0"));
        sun = Prim(PrimitiveType.Sphere, root, new Vector3(.7f, -.3f, 3f), Vector3.one * .35f, Mat(GOLD, 0, H("#FFB347"))).transform;
        GlowQuad(sun, Vector3.zero, 3f, H("#FFCF8A"));
        budMats = new Material[10];
        for (int i = 0; i < 10; i++)
        {
            float a = Mathf.Lerp(-.9f, .9f, i / 9f);
            budMats[i] = Mat(BUD, .4f, Color.black);
            Prim(PrimitiveType.Sphere, root, new Vector3(Mathf.Sin(a) * .22f, .006f, .2f + (1 - Mathf.Cos(a)) * .1f), Vector3.one * .014f, budMats[i]);
        }
    }
    void FlowerRep()
    {
        pulse = 1;
        var b = new GameObject("papillon").transform;
        b.SetParent(root, true);
        b.position = flowerHead.position;
        Color c = WING[count % WING.Length];
        var wm = Mat(c, .3f, c * .25f);
        var wings = new Transform[2];
        for (int s = 0; s < 2; s++)
        {
            var pv = Group(b, Vector3.zero);
            wings[s] = pv;
            float sg = s == 0 ? 1 : -1;
            Prim(PrimitiveType.Sphere, pv, new Vector3(sg * .018f, .006f, 0), new Vector3(.03f, .04f, .002f), wm);
            Prim(PrimitiveType.Sphere, pv, new Vector3(sg * .013f, -.014f, 0), new Vector3(.02f, .024f, .002f), wm);
        }
        Prim(PrimitiveType.Capsule, b, Vector3.zero, new Vector3(.004f, .014f, .004f), Mat(H("#3A1F2B"), .2f));
        float ph = Random.value * 6.28f, rad = .1f + Random.value * .12f;
        Vector3 ctr = flowerHead.position;
        int idx = count;
        fx.Add(new Fx
        {
            dur = 1e6f, keep = true, tr = b,
            step = (f, k) =>
            {
                float t = f.t, a = ph + t * .9f, lift = Mathf.Min(1, t / 1.5f);
                f.tr.position = ctr + new Vector3(Mathf.Cos(a) * rad * (.3f + .7f * lift), lift * (.06f + .05f * Mathf.Sin(t * 1.3f + idx)) + idx * .008f, Mathf.Sin(a) * rad * .7f);
                f.tr.rotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
                float fl = Mathf.Sin(time * 18 + idx) * 60f;
                wings[0].localRotation = Quaternion.Euler(0, fl, 0);
                wings[1].localRotation = Quaternion.Euler(0, -fl, 0);
            }
        });
    }
    void UpdateFlower(float dt)
    {
        float targetOpen = demo ? .5f + .5f * Mathf.Cos(time * 1.8f) : HandOpen();
        open = Mathf.Lerp(open, targetOpen, dt * 10f);
        if (demo && auto)
        {
            if (open < .12f && !closedFlag) { closedFlag = true; AddRep(-1); }
            if (open > .5f) closedFlag = false;
        }
        for (int i = 0; i < hinges.Count; i++)
        {
            bool inner = i >= 10;
            hinges[i].localRotation = Quaternion.Euler(Mathf.Lerp(inner ? 85f : 75f, inner ? 14f : 6f, open), 0, 0);
        }
        pulse = Mathf.Max(0, pulse - dt * 1.5f);
        flowerHead.localScale = Vector3.one * (1 + pulse * .25f);
        halo.localScale = Vector3.one * (.05f + open * .12f + pulse * .1f);
        float p = Mathf.Clamp01(count / (float)goal);
        Color sky = Color.Lerp(DUSK, DAWN, p);
        if (cam) cam.backgroundColor = sky;
        RenderSettings.fogColor = sky;
        sun.localPosition = new Vector3(.7f, Mathf.Lerp(-.3f, .9f, p), 3f);
        for (int i = 0; i < budMats.Length; i++)
        {
            bool on = i < count;
            budMats[i].color = on ? GOLD : BUD;
            budMats[i].SetColor("_EmissionColor", on ? H("#7A4A00") : Color.black);
        }
    }

    /* ================= Univers 2 : la nuit des lucioles ================= */
    readonly Transform[] orbs = new Transform[5];
    Vector3[] heart;
    Transform[] stars;
    LineRenderer line;
    readonly List<Transform> motes = new List<Transform>();

    void BuildNight()
    {
        SetSky(H("#2A1330"), 6f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = H("#4A2A55");
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, -.001f, .3f), new Vector3(3f, .001f, 3f), Mat(H("#3A1C3F"), .05f));
        var moon = Prim(PrimitiveType.Sphere, root, new Vector3(-.9f, 1.1f, 3f), Vector3.one * .18f, Mat(H("#FFF3E0"), 0, H("#FFE9C8"))).transform;
        GlowQuad(moon, Vector3.zero, 6f, H("#FFE9C8") * .6f);
        Color[] fc = { GOLD, H("#FF8FB1"), H("#C9A0FF"), H("#8FD3FF"), H("#9FF0C8") };
        for (int i = 0; i < 5; i++)
        {
            orbs[i] = GlowQuad(root, Vector3.zero, .04f, fc[i]);
            orbs[i].gameObject.SetActive(tips[i] != null);
        }
        heart = new Vector3[12];
        stars = new Transform[12];
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * Mathf.PI * 2, s = Mathf.Sin(a);
            float x = 16 * s * s * s;
            float y = 13 * Mathf.Cos(a) - 5 * Mathf.Cos(2 * a) - 2 * Mathf.Cos(3 * a) - Mathf.Cos(4 * a);
            heart[i] = new Vector3(x * .018f, .45f + y * .018f, 1.1f);
            stars[i] = GlowQuad(root, heart[i], .03f, H("#FFF3C4") * .5f);
        }
        var lg = new GameObject("constellation");
        lg.transform.SetParent(root, false);
        line = lg.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.widthMultiplier = .004f;
        line.material = new Material(Shader.Find("Sprites/Default"));
        line.startColor = line.endColor = new Color(1f, .85f, .9f, .6f);
        line.positionCount = 0;
        motes.Clear();
        for (int i = 0; i < 30; i++)
            motes.Add(GlowQuad(root, new Vector3(Random.Range(-.8f, .8f), Random.Range(0f, .7f), Random.Range(0f, 1.2f)), Random.Range(.008f, .016f), H("#FFE9A8")));
    }
    void NightRep(int finger)
    {
        int g = (count - 1) % 4;
        Vector3 a = finger >= 0 && finger < 5 && tips[finger] ? tips[finger].position : root.position + Vector3.up * .05f;
        Vector3 b = root.TransformPoint(heart[g * 3 + 1]);
        var q = GlowQuad(root, Vector3.zero, .035f, H("#FFF0A0"));
        q.position = a;
        fx.Add(new Fx
        {
            dur = 1.4f, tr = q, a = a, b = b, c = (a + b) * .5f + Vector3.up * .25f + root.right * .15f,
            step = (f, k) =>
            {
                float u = 1 - k;
                f.tr.position = u * u * f.a + 2 * u * k * f.c + k * k * f.b;
                if (k >= 1) LightStars(g);
            }
        });
    }
    void LightStars(int g)
    {
        for (int j = g * 3; j < g * 3 + 3; j++)
        {
            SetGlow(stars[j].GetComponent<Renderer>().sharedMaterial, H("#FFF3C4"));
            stars[j].localScale = Vector3.one * .07f;
        }
        lit = Mathf.Max(lit, g * 3 + 3);
        int n = lit >= 12 ? 13 : lit;
        line.positionCount = n;
        for (int j = 0; j < n; j++) line.SetPosition(j, heart[j % 12]);
    }
    void UpdateNight(float dt)
    {
        for (int i = 0; i < 5; i++)
        {
            if (!tips[i] || !orbs[i]) continue;
            orbs[i].position = tips[i].position;
            bool on = i == target || (i == 0 && target > 0);
            orbs[i].localScale = Vector3.one * (on ? .055f + Mathf.Sin(time * 5) * .01f : .025f);
        }
        for (int j = 0; j < lit && j < 12; j++)
            stars[j].localScale = Vector3.one * Mathf.Max(.045f + Mathf.Sin(time * 2 + j) * .005f, stars[j].localScale.x - dt * .05f);
        for (int i = 0; i < motes.Count; i++)
            if (motes[i]) motes[i].localPosition += new Vector3(Mathf.Cos(time * .7f + i), Mathf.Sin(time + i), 0) * .002f * dt * 10f;
    }

    /* ================================================================== */
    void Update()
    {
        float dt = Time.deltaTime;
        time += dt;
        DemoKeys(dt);
        if (world < 0) return;

        for (int i = fx.Count - 1; i >= 0; i--)
        {
            if (i >= fx.Count) continue;
            var f = fx[i];
            if (f.tr == null) { fx.RemoveAt(i); continue; }
            f.t += dt;
            if (f.t < 0) continue;
            float k = Mathf.Clamp01(f.t / f.dur);
            f.step(f, k);
            if (k >= 1) { if (!f.keep) Destroy(f.tr.gameObject); fx.RemoveAt(i); }
        }

        if (world == 1) UpdateFlower(dt);
        else if (world == 2) UpdateNight(dt);

        if (cheerText)
        {
            cheerT -= dt;
            cheerText.alpha = Mathf.Clamp01(cheerT / .4f);
            cheerText.transform.localScale = Vector3.one * (1 + Mathf.Clamp01(cheerT - 1f) * .8f);
        }
        if (hideT > 0) { hideT -= dt; if (hideT <= 0) { hideT = -1; Clear(); } }
    }

    void LateUpdate()
    {
        if (world < 0) return;
        if (cam)
        {
            var r = cam.transform.rotation;
            for (int i = billboards.Count - 1; i >= 0; i--)
            {
                if (billboards[i] == null) billboards.RemoveAt(i);
                else billboards[i].rotation = r;
            }
        }
        if (hideOldVisuals)
            foreach (var n in OLD)
            {
                var g = GameObject.Find(n);
                if (g) { var rd = g.GetComponent<Renderer>(); if (rd) rd.enabled = false; }
            }
    }

    /* ---------- touches de démo ---------- */
    void DemoKeys(float dt)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.F1)) ShowWorld(0, true);
        if (Input.GetKeyDown(KeyCode.F2)) ShowWorld(1, true);
        if (Input.GetKeyDown(KeyCode.F3)) { ShowWorld(2, true); SetTarget(1); }
        if (Input.GetKeyDown(KeyCode.F4) && world >= 0) FinishWorld();
        if (Input.GetKeyDown(KeyCode.Space)) DemoRep();
        if (Input.GetKeyDown(KeyCode.D)) auto = !auto;
#endif
        if (auto && world >= 0 && world != 1 && !bravo)
        {
            autoT += dt;
            if (autoT > 1.3f) { autoT = 0; DemoRep(); }
        }
    }
    void DemoRep()
    {
        if (world == 0) AddRep(1);
        else if (world == 1) AddRep(-1);
        else if (world == 2)
        {
            if (target < 0) SetTarget(1);
            else if (target >= 4) FinishWorld();
            else SetTarget(target + 1);
        }
    }
}
