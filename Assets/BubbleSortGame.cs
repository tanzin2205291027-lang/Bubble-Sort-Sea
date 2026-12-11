// Bubble Sort Sea - a cute underwater colour-sorting puzzle.
// Click a tube to pick up its top bubble, click another tube to drop it.
// A bubble can only go on an empty spot or on a bubble of the same colour. Fill every tube with one colour!
// One file: press Play in any scene and it builds everything (art, levels, sound, UI) by itself.
using System.Collections.Generic;
using UnityEngine;

public class BubbleSortGame : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindAnyObjectByType<BubbleSortGame>() != null) return;
        new GameObject("BubbleSortGame").AddComponent<BubbleSortGame>();
    }

    // ---------------- levels (bottom -> top, checked solvable) ----------------
    class LevelDef { public string name; public int par; public int[][] tubes; }
    static readonly LevelDef[] Levels =
    {
        new LevelDef { name = "Coral Cove", par = 9, tubes = new[] {
            new[]{0,1,0,1}, new[]{2,1,0,0}, new[]{2,2,2,1}, new int[0], new int[0] } },
        new LevelDef { name = "Kelp Forest", par = 17, tubes = new[] {
            new[]{1,2,3,2}, new[]{4,0,4,4}, new[]{0,3,3,2}, new[]{4,0,2,1}, new[]{3,0,1,1}, new int[0], new int[0] } },
        new LevelDef { name = "Deep Blue", par = 25, tubes = new[] {
            new[]{5,0,2,6}, new[]{0,0,3,2}, new[]{1,3,0,3}, new[]{5,1,6,5}, new[]{2,4,6,4}, new[]{4,6,3,2}, new[]{1,5,1,4}, new int[0], new int[0] } },
    };
    static readonly string[] BallHex = { "#FF6B6B", "#FFA94D", "#FFD43B", "#51CF66", "#339AF0", "#9775FA", "#F06595" };
    const int Cap = 4;
    const float Pitch = 1.45f, SlotGap = 0.8f, TubeY = -0.75f;

    // ---------------- runtime ----------------
    class Ball { public Transform t; public int color; public List<Vector2> path = new List<Vector2>(); }
    class Tube { public Transform t; public SpriteRenderer glow; public List<Ball> balls = new List<Ball>(); public float x, shake; public bool capped; public Transform cap; }
    class Bit { public Transform t; public SpriteRenderer sr; public Vector2 v; public float life, max, grav, size; }
    class Drift { public Transform t; public float speed, wob, phase; }

    enum State { Title, Playing, LevelDone, Won }
    State state = State.Title;
    int level, moves, totalMoves, starsTotal, lastStars;
    int selected = -1, hintFrom = -1, hintTo = -1;
    float hintTimer, sayTimer, doneTimer;
    string say = "";
    bool muted;
    readonly List<Tube> tubes = new List<Tube>();
    readonly List<int[]> undo = new List<int[]>();
    readonly List<Bit> bits = new List<Bit>();
    readonly List<Drift> drifts = new List<Drift>();
    readonly List<Transform> weeds = new List<Transform>();
    readonly List<Transform> rays = new List<Transform>();
    Transform levelRoot, octo, bgT, sand;
    Camera cam; Material mat;
    Sprite[] sBall; Sprite sTubeBack, sTubeFront, sGlow, sCap, sOcto, sOctoHappy, sRay, sWeed, sRing, sStar, sDot, sGrad, sSand, sShell;
    Texture2D roundTex, starTex; GUIStyle roundStyle, textStyle;
    AudioSource au, music; AudioClip aPick, aDrop, aNo, aDone, aWin;
    System.Random rng = new System.Random();
    static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

    // ---------------- setup ----------------
    void Start()
    {
        Application.targetFrameRate = 60;
        cam = Camera.main;
        if (cam == null) { cam = new GameObject("Main Camera").AddComponent<Camera>(); cam.tag = "MainCamera"; }
        cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("#0B3C6E");
        var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh != null) mat = new Material(sh);
        MakeArt();
        BuildScenery();

        if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
        au = gameObject.AddComponent<AudioSource>();
        aPick = Tone(0.18f, t => Mathf.Sin(2 * Mathf.PI * (380 + 1600 * t) * t) * Mathf.Exp(-t * 18));
        aDrop = Tone(0.22f, t => Mathf.Sin(2 * Mathf.PI * (900 - 1500 * t) * t) * Mathf.Exp(-t * 16));
        aNo = Tone(0.25f, t => (Mathf.Sin(2 * Mathf.PI * 180 * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 190 * t)) * Mathf.Exp(-t * 10) * 0.7f);
        aDone = Tone(0.6f, t => Note(t, new[] { 784f, 988f, 1318.5f }, 0.1f));
        aWin = Tone(1.4f, t => Note(t, new[] { 523.3f, 659.3f, 784f, 988f, 1046.5f, 1318.5f }, 0.12f));
        music = gameObject.AddComponent<AudioSource>();
        music.clip = MakeMusic(); music.loop = true; music.volume = 0.2f; music.Play();

        level = 0; BuildLevel(); state = State.Title;
        Say("Hi! I'm Inky. Let's sort some bubbles!", 99);
    }

    static float Note(float t, float[] f, float step)
    {
        int i = Mathf.Min(f.Length - 1, (int)(t / step)); float lt = t - i * step;
        return Mathf.Sin(2 * Mathf.PI * f[i] * t) * Mathf.Exp(-lt * (i == f.Length - 1 ? 4 : 12)) * 0.6f;
    }
    AudioClip Tone(float len, System.Func<float, float> f)
    {
        int sr = 44100, n = (int)(sr * len); var d = new float[n];
        for (int i = 0; i < n; i++) d[i] = f(i / (float)sr) * 0.45f;
        var c = AudioClip.Create("tone", n, 1, sr, false); c.SetData(d, 0); return c;
    }
    void Play(AudioClip c) { if (au && c) au.PlayOneShot(c); }

    // calm underwater loop: A minor pentatonic arpeggios, soft bass, gentle "bloop"s
    AudioClip MakeMusic()
    {
        int sr = 44100; float beat = 0.4f; int beats = 32, n = (int)(sr * beat * beats);
        float[] sc = { 440f, 523.3f, 587.3f, 659.3f, 784f, 880f };
        int[] mel = { 0, 2, 4, 2, 1, 3, 5, 3, 0, 2, 4, 5, 4, 2, 1, -1, 3, 4, 5, 4, 2, 1, 0, -1, 1, 2, 4, 2, 3, 1, 0, -1 };
        float[] bass = { 110f, 110f, 87.3f, 98f, 110f, 110f, 87.3f, 82.4f };
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr; int b = (int)(t / beat); float lt = t - b * beat, v = 0;
            if (mel[b] >= 0) { float f = sc[mel[b]]; v += (Mathf.Sin(2 * Mathf.PI * f * t) + 0.2f * Mathf.Sin(6 * Mathf.PI * f * t)) * Mathf.Exp(-lt * 3.5f) * 0.28f; }
            int bb = b / 4; float blt = t - bb * 4 * beat;
            v += Mathf.Sin(2 * Mathf.PI * bass[bb % bass.Length] * t) * Mathf.Min(1, blt * 8) * Mathf.Exp(-blt * 0.8f) * 0.22f;
            if (b % 8 == 6) v += Mathf.Sin(2 * Mathf.PI * (300 + 900 * lt) * t) * Mathf.Exp(-lt * 25) * 0.12f;
            d[i] = v * 0.55f;
        }
        var c = AudioClip.Create("music", n, 1, sr, false); c.SetData(d, 0); return c;
    }

    SpriteRenderer Spr(string name, Sprite s, Vector2 p, float scale, int order, Color col, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(p.x, p.y, 0);
        go.transform.localScale = Vector3.one * scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s; sr.sortingOrder = order; sr.color = col;
        if (mat) sr.sharedMaterial = mat;
        return sr;
    }

    // ---------------- scenery (sea, light, weeds, sand, octopus) ----------------
    void BuildScenery()
    {
        var root = new GameObject("Sea").transform;
        bgT = Spr("Water", sGrad, Vector2.zero, 1, -100, Color.white, root).transform;
        for (int i = 0; i < 4; i++)
        {
            var r = Spr("LightRay", sRay, new Vector2(-6 + i * 4.2f, 5.5f), 1, -90, new Color(1, 1, 1, 0.13f), root);
            r.transform.localScale = new Vector3(6f + (i % 2) * 3, 9, 1);
            rays.Add(r.transform);
        }
        sand = Spr("Sand", sSand, new Vector2(0, -5.4f), 1, -60, Color.white, root).transform;
        sand.localScale = new Vector3(30, 0.4f, 1);
        for (int i = 0; i < 10; i++)
        {
            float x = -13 + i * 2.9f + (float)rng.NextDouble();
            var w = Spr("Seaweed", sWeed, new Vector2(x, -4.6f), 1, -70, Color.Lerp(Hex("#2F9E44"), Hex("#63E6BE"), (float)rng.NextDouble()), root);
            w.transform.localScale = new Vector3(0.9f, 1.2f + (float)rng.NextDouble() * 1.4f, 1);
            weeds.Add(w.transform);
        }
        for (int i = 0; i < 6; i++)
            Spr("Shell", sShell, new Vector2(-11 + i * 4.3f, -4.55f - (float)rng.NextDouble() * 0.3f), 0.45f, -55, Color.Lerp(Hex("#FFD8A8"), Hex("#FFC9C9"), (float)rng.NextDouble()), root);
        for (int i = 0; i < 26; i++)
        {
            var b = Spr("Bubble", sRing, new Vector2((float)rng.NextDouble() * 26 - 13, (float)rng.NextDouble() * 12 - 6), 0.12f + (float)rng.NextDouble() * 0.3f, -50, new Color(1, 1, 1, 0.35f), root);
            drifts.Add(new Drift { t = b.transform, speed = 0.4f + (float)rng.NextDouble() * 0.8f, wob = 0.2f + (float)rng.NextDouble() * 0.4f, phase = (float)rng.NextDouble() * 6 });
        }
        octo = Spr("Inky", sOcto, Vector2.zero, 1.6f, 20, Color.white, root).transform;
    }

    // ---------------- level ----------------
    float TubesHalfWidth => (tubes.Count - 1) * Pitch / 2f + 0.6f;
    Vector2 SlotPos(int tube, int i) => new Vector2(tubes[tube].x, TubeY - 1.49f + i * SlotGap);
    Vector2 LiftPos(int tube) => new Vector2(tubes[tube].x, TubeY + 2.65f);

    void BuildLevel()
    {
        if (levelRoot) Destroy(levelRoot.gameObject);
        levelRoot = new GameObject("Level " + (level + 1)).transform;
        tubes.Clear(); undo.Clear(); selected = -1; hintFrom = hintTo = -1; moves = 0;
        var L = Levels[level]; int n = L.tubes.Length;
        for (int i = 0; i < n; i++)
        {
            float x = (i - (n - 1) / 2f) * Pitch;
            var tt = new GameObject("Tube " + (i + 1)).transform; tt.SetParent(levelRoot, false); tt.localPosition = new Vector3(x, TubeY, 0);
            var tube = new Tube { t = tt, x = x };
            tube.glow = Spr("Glow", sGlow, Vector2.zero, 1, 1, new Color(1, 1, 1, 0), tt);
            Spr("Shadow", sDot, new Vector2(0, -2.0f), 1, 0, new Color(0, 0.05f, 0.15f, 0.35f), tt).transform.localScale = new Vector3(1.3f, 0.3f, 1);
            Spr("Back", sTubeBack, Vector2.zero, 1, 2, Color.white, tt);
            Spr("Front", sTubeFront, Vector2.zero, 1, 9, Color.white, tt);
            tubes.Add(tube);
        }
        for (int i = 0; i < n; i++)
            foreach (int c in L.tubes[i])
            {
                var b = new Ball { color = c };
                b.t = Spr("Bubble", sBall[c], SlotPos(i, tubes[i].balls.Count), 0.74f, 5, Color.white, levelRoot).transform;
                tubes[i].balls.Add(b);
            }
    }

    bool CanMove(int a, int b)
    {
        if (a == b || tubes[a].balls.Count == 0 || tubes[b].balls.Count >= Cap || tubes[b].capped) return false;
        return tubes[b].balls.Count == 0 || Top(b).color == Top(a).color;
    }
    Ball Top(int i) => tubes[i].balls[tubes[i].balls.Count - 1];
    bool Complete(int i) => tubes[i].balls.Count == Cap && tubes[i].balls.TrueForAll(b => b.color == tubes[i].balls[0].color);

    void ClickTube(int i)
    {
        hintFrom = hintTo = -1;
        if (selected < 0)
        {
            if (tubes[i].balls.Count == 0 || tubes[i].capped) { tubes[i].shake = 0.3f; Play(aNo); return; }
            selected = i; var b = Top(i); b.path.Clear(); b.path.Add(LiftPos(i)); Play(aPick);
            return;
        }
        if (i == selected)
        {
            var b = Top(i); b.path.Clear(); b.path.Add(SlotPos(i, tubes[i].balls.Count - 1)); selected = -1; Play(aDrop);
            return;
        }
        if (!CanMove(selected, i))
        {
            tubes[i].shake = 0.35f; Play(aNo);
            if (tubes[i].balls.Count >= Cap) Say("That tube is full!", 2); else Say("Colours must match!", 2);
            return;
        }
        DoMove(selected, i, true);
        selected = -1;
    }

    void DoMove(int a, int b, bool record)
    {
        var ball = Top(a); tubes[a].balls.RemoveAt(tubes[a].balls.Count - 1);
        ball.path.Clear();
        if ((ball.t.localPosition - (Vector3)LiftPos(a)).sqrMagnitude > 0.01f) ball.path.Add(LiftPos(a));
        ball.path.Add(LiftPos(b));
        tubes[b].balls.Add(ball);
        ball.path.Add(SlotPos(b, tubes[b].balls.Count - 1));
        if (record) { undo.Add(new[] { a, b }); moves++; }
        Play(aDrop);
        if (Complete(b) && !tubes[b].capped)
        {
            tubes[b].capped = true;
            tubes[b].cap = Spr("Cork", sCap, new Vector2(tubes[b].x, TubeY + 4.5f), 0.9f, 10, Color.white, levelRoot).transform;
            Play(aDone); Burst(new Vector2(tubes[b].x, TubeY + 2.2f), Hex(BallHex[ball.color]), 18);
            Say(new[] { "Yay! One done!", "So pretty!", "Bubble-tastic!", "Great job!" }[rng.Next(4)], 2);
        }
        bool won = true;
        for (int i = 0; i < tubes.Count; i++) if (tubes[i].balls.Count != 0 && !tubes[i].capped) won = false;
        if (won)
        {
            lastStars = moves <= Levels[level].par + 4 ? 3 : moves <= Levels[level].par * 1.7f ? 2 : 1;
            starsTotal += lastStars; totalMoves += moves;
            state = State.LevelDone; doneTimer = 0; Play(aWin);
            for (int i = 0; i < tubes.Count; i++) Burst(new Vector2(tubes[i].x, TubeY + 1), Hex(BallHex[i % BallHex.Length]), 12);
            Say("You did it!!", 99);
        }
    }

    void Undo()
    {
        if (undo.Count == 0 || state != State.Playing) return;
        if (selected >= 0) { var sb = Top(selected); sb.path.Clear(); sb.path.Add(SlotPos(selected, tubes[selected].balls.Count - 1)); selected = -1; }
        var m = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1);
        var tb = tubes[m[1]];
        if (tb.capped) { tb.capped = false; if (tb.cap) Destroy(tb.cap.gameObject); }
        var ball = Top(m[1]); tb.balls.RemoveAt(tb.balls.Count - 1);
        tubes[m[0]].balls.Add(ball);
        ball.path.Clear(); ball.path.Add(LiftPos(m[1])); ball.path.Add(LiftPos(m[0])); ball.path.Add(SlotPos(m[0], tubes[m[0]].balls.Count - 1));
        moves++; Play(aPick);
    }

    void Hint()
    {
        if (state != State.Playing) return;
        if (selected >= 0) { var sb = Top(selected); sb.path.Clear(); sb.path.Add(SlotPos(selected, tubes[selected].balls.Count - 1)); selected = -1; }
        var st = new List<List<int>>();
        foreach (var t in tubes) st.Add(t.balls.ConvertAll(b => b.color));
        var mv = Solver.FirstMove(st);
        if (mv == null) { Say("Hmm, try Undo or Restart!", 3); return; }
        hintFrom = mv[0]; hintTo = mv[1]; hintTimer = 3;
        Say("Move a bubble from tube " + (hintFrom + 1) + " to tube " + (hintTo + 1) + "!", 3);
    }

    void Say(string s, float time) { say = s; sayTimer = time; }

    void Burst(Vector2 at, Color c, int n)
    {
        for (int i = 0; i < n; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2, sp = 2 + (float)rng.NextDouble() * 3;
            bool star = rng.Next(2) == 0;
            var sr = Spr("Bit", star ? sStar : sRing, at, 1, 30, star ? Color.Lerp(c, Color.white, 0.3f) : new Color(1, 1, 1, 0.9f), levelRoot);
            float life = 0.9f + (float)rng.NextDouble() * 0.6f, size = star ? 0.25f : 0.2f + (float)rng.NextDouble() * 0.15f;
            bits.Add(new Bit { t = sr.transform, sr = sr, v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp + Vector2.up, life = life, max = life, grav = star ? 4 : -2, size = size });
        }
    }

    // ---------------- loop ----------------
    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f), tt = Time.time;
        float half = Mathf.Max(TubesHalfWidth + 2.9f, 6.5f), aspect = Mathf.Max(0.3f, cam.aspect);
        cam.orthographicSize = Mathf.Max(4.9f, half / aspect);
        cam.transform.position = new Vector3(0, 0, -10);
        float camW = cam.orthographicSize * aspect, camH = cam.orthographicSize;
        bgT.localScale = new Vector3(camW * 2 + 2, (camH * 2 + 2) / 32f, 1);
        sand.localPosition = new Vector3(0, -camH - 0.4f, 0);
        for (int i = 0; i < rays.Count; i++) { rays[i].localRotation = Quaternion.Euler(0, 0, -15 + Mathf.Sin(tt * 0.3f + i * 1.7f) * 6); rays[i].localPosition = new Vector3(-camW + (i + 0.5f) * camW * 0.55f, camH + 0.5f, 0); }
        for (int i = 0; i < weeds.Count; i++)
        {
            weeds[i].localRotation = Quaternion.Euler(0, 0, Mathf.Sin(tt * 1.1f + i) * 7);
            var p = weeds[i].localPosition; p.y = -camH - 0.1f; weeds[i].localPosition = p;
        }
        foreach (var d in drifts)
        {
            var p = d.t.localPosition; p.y += d.speed * dt; p.x += Mathf.Sin(tt * 2 + d.phase) * d.wob * dt;
            if (p.y > camH + 0.5f) { p.y = -camH - 0.5f; p.x = (float)rng.NextDouble() * camW * 2 - camW; }
            d.t.localPosition = p;
        }
        bool happy = state == State.LevelDone || state == State.Won || sayTimer > 0 && (say.StartsWith("Yay") || say.StartsWith("So") || say.StartsWith("Bubble") || say.StartsWith("Great"));
        octo.GetComponent<SpriteRenderer>().sprite = happy ? sOctoHappy : sOcto;
        octo.localPosition = new Vector3(-camW + 1.5f, -camH + 1.9f + Mathf.Sin(tt * 2) * 0.12f + (happy ? Mathf.Abs(Mathf.Sin(tt * 8)) * 0.25f : 0), 0);
        octo.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(tt * 1.5f) * 4);

        for (int i = 0; i < tubes.Count; i++)
        {
            var tb = tubes[i];
            tb.shake = Mathf.Max(0, tb.shake - dt);
            tb.t.localPosition = new Vector3(tb.x + (tb.shake > 0 ? Mathf.Sin(tt * 70) * 0.08f : 0), TubeY, 0);
            float g = 0; Color gc = Color.white;
            if (i == selected) { g = 0.55f; gc = Hex("#FFF3BF"); }
            if (hintTimer > 0 && (i == hintFrom || i == hintTo)) { g = 0.5f + Mathf.Sin(tt * 8) * 0.3f; gc = Hex("#96F2D7"); }
            if (tb.capped) { g = Mathf.Max(g, 0.35f); gc = Hex(BallHex[tb.balls[0].color]); }
            tb.glow.color = new Color(gc.r, gc.g, gc.b, Mathf.MoveTowards(tb.glow.color.a, g, dt * 3));
            if (tb.cap)
            {
                var cp = tb.cap.localPosition; cp.y = Mathf.MoveTowards(cp.y, TubeY + 2.05f, dt * 9); tb.cap.localPosition = cp;
                tb.cap.localPosition = new Vector3(tb.x, cp.y, 0);
            }
            for (int k = 0; k < tb.balls.Count; k++)
            {
                var b = tb.balls[k];
                if (b.path.Count > 0)
                {
                    var p = Vector2.MoveTowards(b.t.localPosition, b.path[0], dt * 16);
                    b.t.localPosition = p;
                    if ((p - b.path[0]).sqrMagnitude < 1e-5f) b.path.RemoveAt(0);
                }
                else if (i == selected && k == tb.balls.Count - 1)
                    b.t.localPosition = LiftPos(i) + new Vector2(0, Mathf.Sin(tt * 6) * 0.1f);
                else if (tb.capped)
                    b.t.localPosition = SlotPos(i, k) + new Vector2(0, Mathf.Sin(tt * 3 + k) * 0.03f);
                float sq = Mathf.Sin(tt * 4 + i + k * 1.3f) * 0.02f;
                b.t.localScale = new Vector3(0.74f + sq, 0.74f - sq, 1);
            }
        }
        hintTimer -= dt; sayTimer -= dt;
        if (state == State.LevelDone) doneTimer += dt;

        for (int i = bits.Count - 1; i >= 0; i--)
        {
            var b = bits[i];
            b.v.y -= b.grav * dt; b.v *= 1 - 1.4f * dt; b.life -= dt;
            b.t.localPosition = (Vector2)b.t.localPosition + b.v * dt; b.t.Rotate(0, 0, 200 * dt);
            float k = b.life / b.max; b.t.localScale = Vector3.one * b.size * Mathf.Min(1, k * 2.5f);
            var c = b.sr.color; c.a = Mathf.Clamp01(k * 2); b.sr.color = c;
            if (b.life <= 0) { Destroy(b.t.gameObject); bits.RemoveAt(i); }
        }
    }

    void StartLevel(int l) { level = l; BuildLevel(); state = State.Playing; Say("Level " + (l + 1) + ": " + Levels[l].name + "!", 2.5f); }

    // ---------------- UI ----------------
    void OnGUI()
    {
        if (roundStyle == null)
        {
            roundStyle = new GUIStyle { border = new RectOffset(22, 22, 22, 22) };
            roundStyle.normal.background = roundTex;
            textStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
        }
        var e = Event.current;
        Vector2 rawMouse = e.mousePosition;
        float s = Screen.height / 720f, VW = Screen.width / s;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
        Color ink = Hex("#0B3C6E"), soft = Hex("#3B6EA5");

        if (state != State.Title)
        {
            Pill(new Rect(24, 18, 380, 60), new Color(1, 1, 1, 0.9f));
            Text(new Rect(24, 18, 380, 60), "Level " + (level + 1) + "/3  •  " + Levels[level].name, 26, ink, TextAnchor.MiddleCenter, true);
            Pill(new Rect(416, 18, 170, 60), new Color(1, 1, 1, 0.9f));
            Text(new Rect(416, 18, 170, 60), "Moves: " + moves, 26, ink, TextAnchor.MiddleCenter, true);
        }
        if (SmallBtn(new Rect(VW - 190, 22, 166, 48), muted ? "Music: off" : "Music: on"))
        { muted = !muted; music.mute = muted; }

        if (state == State.Playing)
        {
            float bw = 160, gap = 16, total = bw * 3 + gap * 2, bx = VW / 2 - total / 2, by = 720 - 84;
            if (Btn(new Rect(bx, by, bw, 60), "Undo", Hex("#4DABF7"), 26)) Undo();
            if (Btn(new Rect(bx + bw + gap, by, bw, 60), "Restart", Hex("#FF8787"), 26)) { BuildLevel(); Say("Fresh start!", 1.5f); }
            if (Btn(new Rect(bx + 2 * (bw + gap), by, bw, 60), "Hint", Hex("#38D9A9"), 26)) Hint();
        }

        // Inky's speech bubble
        if (sayTimer > 0 && say != "")
        {
            Vector3 sp = cam.WorldToScreenPoint(octo.position + new Vector3(0.9f, 1.5f, 0));
            float x = sp.x / s, y = (Screen.height - sp.y) / s - 90, w = 300;
            float a = Mathf.Clamp01(sayTimer * 3);
            Pill(new Rect(x, y, w, 84), new Color(1, 1, 1, 0.95f * a));
            GUI.color = new Color(1, 1, 1, 0.95f * a); GUI.DrawTexture(new Rect(x + 10, y + 74, 22, 22), roundTex); GUI.color = Color.white;
            Text(new Rect(x + 16, y + 6, w - 32, 72), say, 21, new Color(ink.r, ink.g, ink.b, a), TextAnchor.MiddleCenter, true);
        }

        if (state == State.Title) TitleCard(VW, ink, soft);
        else if (state == State.LevelDone && doneTimer > 1.0f) DoneCard(VW, ink, soft);
        else if (state == State.Won) WinCard(VW, ink, soft);

        // tube clicks: anything the buttons did not take
        if (state == State.Playing && e.type == EventType.MouseDown && e.button == 0)
        {
            Vector3 w = cam.ScreenToWorldPoint(new Vector3(rawMouse.x, Screen.height - rawMouse.y, 0));
            for (int i = 0; i < tubes.Count; i++)
                if (Mathf.Abs(w.x - tubes[i].x) < Pitch / 2f && w.y > TubeY - 2.3f && w.y < TubeY + 3.2f) { ClickTube(i); e.Use(); break; }
        }
        GUI.matrix = Matrix4x4.identity;
    }

    void Card(float VW, float w, float h, out float x, out float y)
    {
        GUI.color = new Color(0.02f, 0.1f, 0.25f, 0.45f); GUI.DrawTexture(new Rect(0, 0, VW, 720), Texture2D.whiteTexture); GUI.color = Color.white;
        x = VW / 2 - w / 2; y = 360 - h / 2;
        Pill(new Rect(x, y + 12, w, h), new Color(0, 0.1f, 0.25f, 0.35f));
        Pill(new Rect(x, y, w, h), Color.white);
    }

    void TitleCard(float VW, Color ink, Color soft)
    {
        Card(VW, 620, 470, out float x, out float y);
        Text(new Rect(x, y + 26, 620, 80), "Bubble Sort Sea", 60, ink, TextAnchor.MiddleCenter, true);
        Text(new Rect(x, y + 100, 620, 36), "Help Inky the octopus tidy up the bubbles!", 23, soft, TextAnchor.MiddleCenter, false);
        for (int i = 0; i < 5; i++)
        {
            GUI.DrawTexture(new Rect(x + 170 + i * 58, y + 150, 48, 48), sBall[i].texture);
        }
        string[] rules = { "Click a tube to pick up its top bubble.", "Click another tube to drop it there.", "Only on an empty spot or the same colour.", "Fill each tube with one colour to win!" };
        for (int i = 0; i < rules.Length; i++)
            Text(new Rect(x + 60, y + 214 + i * 36, 500, 34), (i + 1) + ".  " + rules[i], 21, ink, TextAnchor.MiddleLeft, false);
        if (Btn(new Rect(x + 180, y + 376, 260, 70), "Dive in!", Hex("#20C997"), 30)) StartLevel(0);
    }

    void DoneCard(float VW, Color ink, Color soft)
    {
        Card(VW, 520, 380, out float x, out float y);
        Text(new Rect(x, y + 24, 520, 70), "Level clear!", 50, ink, TextAnchor.MiddleCenter, true);
        for (int k = 0; k < 3; k++)
        {
            float t0 = doneTimer - 1.2f - k * 0.2f, sc = t0 <= 0 ? 0 : Mathf.Min(1, t0 * 5) * (1 + 0.25f * Mathf.Exp(-t0 * 6) * Mathf.Sin(t0 * 20));
            float sz = 76 * sc;
            GUI.color = k < lastStars ? Hex("#FFD43B") : new Color(0.85f, 0.9f, 0.95f);
            GUI.DrawTexture(new Rect(x + 260 - 110 + k * 110 - sz / 2, y + 140 - sz / 2, sz, sz), starTex);
        }
        GUI.color = Color.white;
        Text(new Rect(x, y + 190, 520, 36), moves + " moves  (best possible about " + Levels[level].par + ")", 22, soft, TextAnchor.MiddleCenter, false);
        bool last = level >= Levels.Length - 1;
        if (Btn(new Rect(x + 30, y + 270, 210, 64), "Replay", Hex("#4DABF7"), 26)) { starsTotal -= lastStars; totalMoves -= moves; StartLevel(level); }
        if (Btn(new Rect(x + 280, y + 270, 210, 64), last ? "Finish" : "Next level", Hex("#20C997"), 26))
        { if (last) { state = State.Won; Say("You're a bubble master!", 99); } else StartLevel(level + 1); }
    }

    void WinCard(float VW, Color ink, Color soft)
    {
        Card(VW, 560, 420, out float x, out float y);
        Text(new Rect(x, y + 28, 560, 80), "You Win!", 64, ink, TextAnchor.MiddleCenter, true);
        Text(new Rect(x, y + 110, 560, 34), "Every bubble is home. Inky is so happy!", 22, soft, TextAnchor.MiddleCenter, false);
        GUI.color = Hex("#FFD43B"); GUI.DrawTexture(new Rect(x + 190, y + 160, 64, 64), starTex); GUI.color = Color.white;
        Text(new Rect(x + 262, y + 160, 200, 64), starsTotal + " / 9", 40, ink, TextAnchor.MiddleLeft, true);
        Text(new Rect(x, y + 236, 560, 34), "Total moves: " + totalMoves, 22, soft, TextAnchor.MiddleCenter, false);
        if (Btn(new Rect(x + 150, y + 310, 260, 70), "Play again", Hex("#20C997"), 28)) { starsTotal = 0; totalMoves = 0; StartLevel(0); }
    }

    void Pill(Rect r, Color c)
    {
        if (Event.current.type != EventType.Repaint) return;
        GUI.color = c; roundStyle.Draw(r, false, false, false, false); GUI.color = Color.white;
    }
    void Text(Rect r, string t, int size, Color c, TextAnchor al, bool bold)
    {
        textStyle.fontSize = size; textStyle.alignment = al; textStyle.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        textStyle.normal.textColor = c; GUI.Label(r, t, textStyle);
    }
    bool Btn(Rect r, string t, Color col, int fs)
    {
        var e = Event.current; bool hover = r.Contains(e.mousePosition);
        var d = hover ? new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6) : r;
        Pill(new Rect(d.x, d.y + 7, d.width, d.height), new Color(col.r * 0.55f, col.g * 0.55f, col.b * 0.6f, 0.8f));
        Pill(d, hover ? Color.Lerp(col, Color.white, 0.15f) : col);
        Text(d, t, fs, Color.white, TextAnchor.MiddleCenter, true);
        if (e.type == EventType.MouseDown && e.button == 0 && hover) { e.Use(); return true; }
        return false;
    }
    bool SmallBtn(Rect r, string t)
    {
        var e = Event.current; bool hover = r.Contains(e.mousePosition);
        Pill(r, new Color(1, 1, 1, hover ? 0.95f : 0.7f));
        Text(r, t, 19, Hex("#0B3C6E"), TextAnchor.MiddleCenter, true);
        if (e.type == EventType.MouseDown && e.button == 0 && hover) { e.Use(); return true; }
        return false;
    }

    // ---------------- hint solver (weighted A*) ----------------
    static class Solver
    {
        class Node { public List<List<int>> s; public int g; public int[] first; }
        static string Key(List<List<int>> s)
        {
            var parts = new List<string>(); foreach (var t in s) parts.Add(string.Join(",", t)); parts.Sort(); return string.Join("|", parts);
        }
        static bool Done(List<List<int>> s)
        {
            foreach (var t in s) { if (t.Count == 0) continue; if (t.Count != Cap) return false; foreach (var c in t) if (c != t[0]) return false; }
            return true;
        }
        static int H(List<List<int>> s)
        {
            int h = 0; foreach (var t in s) { int k = 0; while (k < t.Count && t[k] == t[0]) k++; h += t.Count - k; } return h;
        }
        public static int[] FirstMove(List<List<int>> start)
        {
            if (Done(start)) return null;
            var open = new List<(float f, int id, Node n)>(); var seen = new HashSet<string> { Key(start) }; int id = 0;
            open.Add((H(start), 0, new Node { s = start, g = 0 }));
            while (open.Count > 0 && id < 25000)
            {
                int bi = 0; for (int i = 1; i < open.Count; i++) if (open[i].f < open[bi].f) bi = i;
                var cur = open[bi].n; open.RemoveAt(bi);
                if (Done(cur.s)) return cur.first;
                var s = cur.s;
                for (int a = 0; a < s.Count; a++)
                {
                    if (s[a].Count == 0) continue;
                    bool uniform = s[a].TrueForAll(c => c == s[a][0]);
                    if (uniform && s[a].Count == Cap) continue;
                    for (int b = 0; b < s.Count; b++)
                    {
                        if (a == b || s[b].Count >= Cap) continue;
                        if (s[b].Count > 0 && s[b][s[b].Count - 1] != s[a][s[a].Count - 1]) continue;
                        if (s[b].Count == 0 && uniform) continue;
                        var n = new List<List<int>>(); foreach (var t in s) n.Add(new List<int>(t));
                        n[b].Add(n[a][n[a].Count - 1]); n[a].RemoveAt(n[a].Count - 1);
                        string k = Key(n); if (!seen.Add(k)) continue;
                        id++;
                        open.Add((cur.g + 1 + H(n) * 1.5f, id, new Node { s = n, g = cur.g + 1, first = cur.first ?? new[] { a, b } }));
                    }
                }
            }
            return null;
        }
    }

    // ---------------- procedural art ----------------
    class Pic
    {
        public int w, h; public Color[] p;
        public Pic(int w, int h) { this.w = w; this.h = h; p = new Color[w * h]; }
        public void Put(int x, int y, Color c, float cov)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            float a = c.a * Mathf.Clamp01(cov); if (a <= 0) return;
            int i = y * w + x; var d = p[i]; float oa = a + d.a * (1 - a);
            p[i] = new Color((c.r * a + d.r * d.a * (1 - a)) / oa, (c.g * a + d.g * d.a * (1 - a)) / oa, (c.b * a + d.b * d.a * (1 - a)) / oa, oa);
        }
        public void Ell(float cx, float cy, float rx, float ry, Color c)
        {
            for (int y = (int)(cy - ry - 2); y <= cy + ry + 2; y++)
                for (int x = (int)(cx - rx - 2); x <= cx + rx + 2; x++)
                {
                    float dx = (x + .5f - cx) / rx, dy = (y + .5f - cy) / ry;
                    Put(x, y, c, (1 - Mathf.Sqrt(dx * dx + dy * dy)) * Mathf.Min(rx, ry) + .5f);
                }
        }
        public void Ring(float cx, float cy, float r, float th, Color c)
        {
            for (int y = (int)(cy - r - th - 2); y <= cy + r + th + 2; y++)
                for (int x = (int)(cx - r - th - 2); x <= cx + r + th + 2; x++)
                {
                    float dx = x + .5f - cx, dy = y + .5f - cy;
                    Put(x, y, c, th / 2 - Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - r) + .5f);
                }
        }
        public void Glow(float cx, float cy, float rx, float ry, Color c)
        {
            for (int y = (int)(cy - ry); y <= cy + ry; y++)
                for (int x = (int)(cx - rx); x <= cx + rx; x++)
                {
                    float dx = (x + .5f - cx) / rx, dy = (y + .5f - cy) / ry, k = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy));
                    Put(x, y, c, k * k);
                }
        }
        float RD(float x, float y, float x0, float y0, float x1, float y1, float rad)
        {
            float cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, hw = (x1 - x0) / 2 - rad, hh = (y1 - y0) / 2 - rad;
            float qx = Mathf.Max(Mathf.Abs(x - cx) - hw, 0), qy = Mathf.Max(Mathf.Abs(y - cy) - hh, 0);
            return Mathf.Sqrt(qx * qx + qy * qy) - rad;
        }
        public void RRect(float x0, float y0, float x1, float y1, float rad, Color c)
        {
            for (int y = (int)y0 - 1; y <= y1; y++) for (int x = (int)x0 - 1; x <= x1; x++) Put(x, y, c, .5f - RD(x + .5f, y + .5f, x0, y0, x1, y1, rad));
        }
        public void RStroke(float x0, float y0, float x1, float y1, float rad, float th, Color c)
        {
            for (int y = (int)y0 - 2; y <= y1 + 1; y++) for (int x = (int)x0 - 2; x <= x1 + 1; x++)
                    Put(x, y, c, th / 2 - Mathf.Abs(RD(x + .5f, y + .5f, x0, y0, x1, y1, rad) + th / 2) + .5f);
        }
        public void Smile(float cx, float cy, float r, float th, Color c, bool up = false)
        {
            for (int y = (int)(cy - r - th - 1); y <= cy + r + th + 1; y++)
                for (int x = (int)(cx - r - th - 1); x <= cx + r + th + 1; x++)
                {
                    float dx = x + .5f - cx, dy = y + .5f - cy;
                    float side = up ? Mathf.Clamp01(dy + .5f) : Mathf.Clamp01(-dy + .5f);
                    Put(x, y, c, Mathf.Clamp01(th - Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - r) + .5f) * side);
                }
        }
        public void Poly(Vector2[] pts, Color c)
        {
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            foreach (var q in pts) { x0 = Mathf.Min(x0, q.x); y0 = Mathf.Min(y0, q.y); x1 = Mathf.Max(x1, q.x); y1 = Mathf.Max(y1, q.y); }
            for (int y = (int)y0 - 1; y <= y1 + 1; y++)
                for (int x = (int)x0 - 1; x <= x1 + 1; x++)
                {
                    float cov = 0;
                    for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) if (InPoly(pts, new Vector2(x + (i + .5f) / 3, y + (j + .5f) / 3))) cov += 1 / 9f;
                    Put(x, y, c, cov);
                }
        }
        public Texture2D Tex()
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels(p); t.Apply(); return t;
        }
        public Sprite Spr(float ppu) => Sprite.Create(Tex(), new Rect(0, 0, w, h), new Vector2(.5f, .5f), ppu);
        public Sprite Spr(float ppu, Vector2 pivot) => Sprite.Create(Tex(), new Rect(0, 0, w, h), pivot, ppu);
    }
    static bool InPoly(Vector2[] p, Vector2 q)
    {
        bool c = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c;
        return c;
    }
    static Vector2[] StarPts(float cx, float cy, float ro, float ri)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++) { float a = Mathf.PI / 2 + i * Mathf.PI / 5, r = i % 2 == 0 ? ro : ri; pts[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r); }
        return pts;
    }

    void MakeArt()
    {
        var dark = Hex("#1D2B3A");
        // kawaii bubbles, one per colour
        sBall = new Sprite[BallHex.Length];
        for (int i = 0; i < BallHex.Length; i++)
        {
            var c = Hex(BallHex[i]); var P = new Pic(128, 128);
            P.Ell(64, 64, 60, 60, Color.white);
            P.Ell(64, 64, 55, 55, c);
            P.Ell(64, 50, 46, 38, Color.Lerp(c, Color.black, 0.12f));
            P.Ell(64, 58, 48, 44, c);
            P.Ell(44, 92, 16, 10, new Color(1, 1, 1, 0.85f)); P.Ell(84, 98, 5, 4, new Color(1, 1, 1, 0.7f));
            int style = i % 3;
            foreach (float ex in new[] { 46f, 82f })
            {
                if (style == 1) P.Smile(ex, 62, 8, 2.6f, dark, true);
                else { P.Ell(ex, 64, 7, 9, dark); P.Ell(ex + 2, 68, 3, 3, Color.white); }
            }
            P.Ell(34, 52, 9, 5, new Color(1, 1, 1, 0.35f)); P.Ell(94, 52, 9, 5, new Color(1, 1, 1, 0.35f));
            if (style == 2) P.Ell(64, 46, 6, 5, dark); else P.Smile(64, 52, 7, 2.2f, dark);
            sBall[i] = P.Spr(128);
        }
        // glass tube: back (tinted water) and front (rim + shine)
        {
            var P = new Pic(128, 500);
            P.RRect(16, 8, 112, 470, 48, new Color(0.75f, 0.95f, 1f, 0.18f));
            sTubeBack = P.Spr(128);
            P = new Pic(128, 500);
            P.RStroke(16, 8, 112, 470, 48, 5, new Color(1, 1, 1, 0.85f));
            P.RRect(28, 70, 40, 440, 6, new Color(1, 1, 1, 0.4f));
            P.RRect(92, 120, 98, 300, 3, new Color(1, 1, 1, 0.25f));
            P.RRect(6, 462, 122, 492, 14, new Color(1, 1, 1, 0.92f));
            P.RRect(12, 478, 116, 488, 5, new Color(0.8f, 0.95f, 1f, 1f));
            sTubeFront = P.Spr(128);
            P = new Pic(160, 520); P.Glow(80, 250, 80, 270, Color.white); sGlow = P.Spr(128);
        }
        // cork cap
        {
            var P = new Pic(128, 80);
            P.RRect(26, 4, 102, 60, 14, Hex("#B07A4F"));
            P.RRect(26, 18, 102, 60, 14, Hex("#D9A066"));
            for (int i = 0; i < 6; i++) P.Ell(38 + i * 11, 40 + (i % 2) * 8, 3, 3, Hex("#B07A4F"));
            P.Ell(64, 68, 14, 10, Hex("#FF6B9A")); P.Ell(52, 72, 8, 6, Hex("#FF6B9A")); P.Ell(76, 72, 8, 6, Hex("#FF6B9A"));
            sCap = P.Spr(128);
        }
        // Inky the octopus (normal + happy)
        for (int v = 0; v < 2; v++)
        {
            var P = new Pic(200, 200); Color body = Hex("#B197FC"), deep = Hex("#845EF7");
            for (int k = 0; k < 6; k++)
            {
                float bx = 40 + k * 24;
                for (int j = 0; j < 9; j++)
                {
                    float yy = 70 - j * 7, xx = bx + Mathf.Sin(j * 0.6f + k) * 6 + (k - 2.5f) * j * 1.6f;
                    P.Ell(xx, yy, 11 - j * 0.6f, 11 - j * 0.6f, j % 3 == 2 ? deep : body);
                }
            }
            P.Ell(100, 115, 70, 62, body);
            P.Ell(78, 150, 20, 12, new Color(1, 1, 1, 0.5f));
            foreach (float ex in new[] { 76f, 124f })
            {
                if (v == 1) P.Smile(ex, 112, 12, 3.5f, dark, true);
                else { P.Ell(ex, 112, 13, 16, Color.white); P.Ell(ex + 2, 110, 8, 10, dark); P.Ell(ex + 5, 115, 3, 3, Color.white); }
            }
            P.Ell(58, 92, 12, 7, new Color(1, 0.45f, 0.6f, 0.6f)); P.Ell(142, 92, 12, 7, new Color(1, 0.45f, 0.6f, 0.6f));
            if (v == 1) { P.Ell(100, 88, 14, 10, dark); P.Ell(100, 84, 8, 4, Hex("#FF8FA3")); } else P.Smile(100, 94, 10, 3, dark);
            if (v == 0) sOcto = P.Spr(200); else sOctoHappy = P.Spr(200);
        }
        // scenery
        {
            var P = new Pic(4, 128);
            for (int y = 0; y < 128; y++) { var c = Color.Lerp(Hex("#0A2F5C"), Hex("#38C9D6"), Mathf.Pow(y / 127f, 1.3f)); for (int x = 0; x < 4; x++) P.p[y * 4 + x] = c; }
            sGrad = Sprite.Create(P.Tex(), new Rect(0, 0, 4, 128), new Vector2(.5f, .5f), 4, 0, SpriteMeshType.FullRect);
            sGrad.texture.wrapMode = TextureWrapMode.Clamp;
            P = new Pic(64, 256);
            for (int y = 0; y < 256; y++) { float k = y / 255f, wdt = 8 + 24 * k; for (int x = 0; x < 64; x++) { float d = Mathf.Abs(x + .5f - 32) - wdt; P.Put(x, y, new Color(1, 1, 1, k * k), Mathf.Clamp01(.5f - d / 6)); } }
            sRay = P.Spr(256, new Vector2(.5f, 1));
            P = new Pic(64, 256);
            for (int j = 0; j < 40; j++) { float yy = 8 + j * 6, xx = 32 + Mathf.Sin(j * 0.35f) * 12; P.Ell(xx, yy, 13 - j * 0.22f, 7, Color.white); }
            sWeed = P.Spr(128, new Vector2(.5f, 0));
            P = new Pic(64, 64); P.Ring(32, 32, 26, 4, Color.white); P.Ell(22, 42, 6, 4, new Color(1, 1, 1, 0.8f)); sRing = P.Spr(64);
            P = new Pic(64, 64); P.Poly(StarPts(32, 31, 29, 13), Color.white); sStar = P.Spr(64);
            P = new Pic(64, 64); P.Glow(32, 32, 32, 32, Color.white); sDot = P.Spr(64);
            P = new Pic(8, 64); for (int y = 0; y < 64; y++) { var c = Color.Lerp(Hex("#E9C46A"), Hex("#F8E1A6"), y / 63f); c.a = y > 56 ? (63 - y) / 7f : 1; for (int x = 0; x < 8; x++) P.p[y * 8 + x] = c; }
            sSand = Sprite.Create(P.Tex(), new Rect(0, 0, 8, 64), new Vector2(.5f, .5f), 8, 0, SpriteMeshType.FullRect);
            P = new Pic(64, 64);
            for (int k = 0; k < 5; k++) { float a = Mathf.PI * (0.15f + k * 0.175f); P.Ell(32 + Mathf.Cos(a) * 14, 14 + Mathf.Sin(a) * 14, 10, 10, Color.white); }
            P.Ell(32, 16, 14, 10, Color.white);
            for (int k = 0; k < 5; k++) { float a = Mathf.PI * (0.15f + k * 0.175f); P.Ell(32 + Mathf.Cos(a) * 10, 14 + Mathf.Sin(a) * 10, 2, 2, new Color(0.8f, 0.6f, 0.5f)); }
            sShell = P.Spr(64);
        }
        { var P = new Pic(64, 64); P.RRect(0, 0, 64, 64, 22, Color.white); roundTex = P.Tex(); }
        { var P = new Pic(96, 96); P.Poly(StarPts(48, 46, 46, 20), Color.white); starTex = P.Tex(); }
    }
}
