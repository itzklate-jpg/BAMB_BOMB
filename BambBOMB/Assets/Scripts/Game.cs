using System.Collections.Generic;
using UnityEngine;

// BAMB BOMB - a Block Blast style puzzle game by yamankinan games.
// Everything (sprites, backgrounds, sounds, music, UI) is created from code.
public class Game : MonoBehaviour
{
    const int N = 8;                 // board is N x N
    const float CellVis = 1.0f;      // blocks fill the whole cell, so neighbouring blocks touch (no gap)
    const float EmptyVis = 0.97f;    // empty board tiles keep a thin grid line
    const float BoardCY = 0.7f;      // board center (world Y)
    const float TrayY = -5.9f;       // pieces tray (world Y)
    const int TraySize = 3;           // how many pieces wait at the bottom (a new set of 3 appears only after all 3 are used)
        const float SlotDX = 3.0f;       // distance between the tray slots
    const float TrayScale = 0.45f;   // pieces are smaller while waiting in the tray
    const float DragLift = 2.0f;     // piece floats above the finger so you can see it
    const float PhoneAspect = 1620f / 2160f;   // game area shape (width / height): 1620 x 2160 = 3:4. The game is always kept in this box.
    const int ThemeStep = 5000;

    // Difficulty picked on the home screen: 0 = Easy, 1 = Normal, 2 = Hard
    static int difficulty = 1;

    // Volumes (0 to 1). Make a number smaller to make that sound quieter.
    const float PlaceVolume = 0.18f;    // the click when you drop a block
    const float ComboVolume = 0.70f;    // line-clear / combo sounds
    const float VoiceVolume = 0.45f;    // "Good / Great / Excellent / Cleared" voices
    const float EndVolume   = 0.70f;    // game over + new best
    const float MusicVolume = 0.55f;    // background music      // background theme changes every 5000 points

    enum Mode { Home, Play }

    static readonly Color[] Palette =
    {
        new Color(0.95f, 0.22f, 0.26f),   // red
        new Color(1.00f, 0.60f, 0.12f),   // orange
        new Color(1.00f, 0.82f, 0.20f),   // yellow
        new Color(0.22f, 0.80f, 0.32f),   // green
        new Color(0.25f, 0.72f, 0.97f),   // light blue
        new Color(0.28f, 0.46f, 1.00f),   // blue
        new Color(0.68f, 0.42f, 0.95f)    // purple
    };
    struct Theme { public Color top, mid, bot, nebA, nebB; public float neb; }
    // 0 = galaxy (first), then it changes every 5000 points and loops around.
    static readonly Theme[] Themes =
    {
        // Block Blast blue (one plain blue background, it never changes)
        new Theme { top = new Color(0.35f,0.50f,0.88f), mid = new Color(0.29f,0.43f,0.82f), bot = new Color(0.23f,0.35f,0.74f), nebA = Color.white, nebB = Color.white, neb = 0f },
    };

    class Shape { public Vector2Int[] cells; public int w, h; }
    class Piece
    {
        public Shape shape; public int color, slot;
        public Transform root; public SpriteRenderer[] srs;
        public Vector3 home, pos; public float scale;
    }
    class Fx
    {
        public SpriteRenderer sr; public Color col; public float t0, dur, spin, size, grav;
        public int kind; public bool burst; public Vector3 pos, vel;
    }
    class Popup { public string text; public Vector3 world; public float t0, size, dur; public Color col; public bool big; }
    class Star { public SpriteRenderer sr; public float phase, speed, size; }
    class Btn
    {
        public GameObject go; public Transform t;
        public SpriteRenderer body;
        public Vector2 size; public string text; public float textSize, textDX;
        public System.Action onClick;
        public bool isToggle, playOnly;
        public Transform knob; public System.Func<bool> getVal;
        public float scale = 1f;
    }

    static List<List<Shape>> families;
    static List<float> famW;

    Camera cam;
    Mode mode = Mode.Home;
    Sprite glossSprite, cellSprite, tileSprite, plainSprite, raysSprite, panelSprite, circleSprite, ringSprite, gearSprite, crownSprite, whiteSprite, homeGradSprite;
    Sprite[] themeSprites;

    // roots
    GameObject homeRoot, playRoot, settingsRoot, overRoot, diffRoot;
    Btn classicBtn;
    bool diffOpen;
    SpriteRenderer bgA, bgB, homeBg, dimSettings, dimOver, fadeSR, flashSR;
    readonly List<SpriteRenderer> fullscreen = new List<SpriteRenderer>();
    Transform bombRoot, fuseTip;
    SpriteRenderer sparkGlow, sparkCore;
    float sparkTimer, gearSpin;
    Transform gearT;

    // board
    readonly int[,] grid = new int[N, N];
    readonly SpriteRenderer[,] cells = new SpriteRenderer[N, N];
    readonly float[,] popTime = new float[N, N];
    readonly bool[,] hot = new bool[N, N];
    readonly bool[,] occ = new bool[N, N];
    readonly SpriteRenderer[] ghost = new SpriteRenderer[12];
    readonly Piece[] tray = new Piece[TraySize];
    readonly List<Fx> fxs = new List<Fx>();
    readonly List<Popup> popups = new List<Popup>();
    readonly List<Star> stars = new List<Star>();
    readonly List<Btn> btns = new List<Btn>();
    Btn pressedBtn;
    Vector2 origin;
    Piece drag;
    Vector3 pointer;
    bool ghostValid; int ghostX, ghostY;

    // state
    int score, best, bestAtStart, combo, missCount;
    float displayScoreF, scorePulse, shake, flash;
    bool gameOver, hasGame, settingsOpen, soundOn = true, musicOn = true, tutorialSeen, announcedBest;
    float overStart;
    int themeIdx, fadeTo = -1; float themeT;
    bool transitioning; float fadeA; int fadeDir; System.Action pendingAct;

    // audio
    AudioSource sfxSrc, voiceSrc, musicSrc;
    AudioClip sPick, sPlace, sOver;
    AudioClip[] sClear;
    AudioClip vCleared, vExcellent, vGreat, vGood;
    AudioClip sPlaceFile, sOverFile, sNewBestFile;
    readonly List<AudioClip> comboClips = new List<AudioClip>();

    Vector3 camBase;
    GUIStyle label, labelI, logo;
    Font uiFont, logoFont;
    AudioClip[] sClick, sPop, sDing;
    readonly List<float> schedT = new List<float>();
    readonly List<AudioClip> schedC = new List<AudioClip>();
    readonly List<float> schedV = new List<float>();
    Transform raysT;
    float unit = 50f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<Game>() != null) return;
        new GameObject("Game").AddComponent<Game>();
    }

    // =====================================================================  SETUP
    void Awake()
    {
        BuildShapes();
        // lock the screen to portrait (phone style), whatever way the iPad is turned
        Screen.autorotateToPortrait = true;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = false;
        Screen.autorotateToLandscapeRight = false;
        Screen.orientation = ScreenOrientation.Portrait;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Application.targetFrameRate = 60;

        cam = Camera.main;
        if (cam == null)
        {
            var cg = new GameObject("Main Camera");
            cg.tag = "MainCamera";
            cam = cg.AddComponent<Camera>();
            cg.AddComponent<AudioListener>();
        }
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        // second camera paints the black bars around the phone-shaped game area
        var barsGo = new GameObject("BarsCamera");
        barsGo.transform.SetParent(transform, false);
        var bars = barsGo.AddComponent<Camera>();
        bars.clearFlags = CameraClearFlags.SolidColor;
        bars.backgroundColor = Color.black;
        bars.cullingMask = 0;
        bars.depth = -100;
        camBase = new Vector3(0f, 0f, -10f);
        cam.transform.position = camBase;
        cam.transform.rotation = Quaternion.identity;

        best = PlayerPrefs.GetInt("best", 0);
        soundOn = PlayerPrefs.GetInt("sound", 1) == 1;
        musicOn = PlayerPrefs.GetInt("music", 1) == 1;
        tutorialSeen = PlayerPrefs.GetInt("tut", 0) == 1;
        difficulty = Mathf.Clamp(PlayerPrefs.GetInt("diff", 1), 0, 2);

        BuildSprites();
        BuildAudio();

        homeRoot = new GameObject("Home"); homeRoot.transform.SetParent(transform, false);
        playRoot = new GameObject("Play"); playRoot.transform.SetParent(transform, false);
        settingsRoot = new GameObject("Settings"); settingsRoot.transform.SetParent(transform, false);
        overRoot = new GameObject("GameOver"); overRoot.transform.SetParent(transform, false);
        diffRoot = new GameObject("Difficulties"); diffRoot.transform.SetParent(homeRoot.transform, false);

        BuildHome();
        BuildDifficulties();
        BuildPlay();
        BuildSettings();
        BuildOver();

        // full-screen fade + flash overlays (always on top)
        fadeSR = MakeFullscreen(transform, new Color(0, 0, 0, 0), 100);
        flashSR = MakeFullscreen(transform, new Color(1, 1, 1, 0), 99);

        ShowHome();
    }

    // ---------------------------------------------------------------- sprites
    void BuildSprites()
    {
        cellSprite = MakeBlockSprite();
        glossSprite = MakeGlossSprite();
        plainSprite = MakeSprite(64, 14f, false, Vector4.zero);
        tileSprite = MakeSprite(64, 4f, false, Vector4.zero);
        panelSprite = MakeSprite(64, 18f, false, new Vector4(22, 22, 22, 22));

        var wt = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var wp = new Color32[16];
        for (int i = 0; i < 16; i++) wp[i] = new Color32(255, 255, 255, 255);
        wt.SetPixels32(wp); wt.Apply();
        whiteSprite = Sprite.Create(wt, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);

        const int MS = 128;
        circleSprite = MakeMask(MS, (u, v) => (1f - Mathf.Sqrt(u * u + v * v)) * MS * 0.5f);
        ringSprite = MakeMask(MS, (u, v) =>
        {
            float d = Mathf.Sqrt(u * u + v * v);
            return Mathf.Min((1f - d) * MS * 0.5f, (d - 0.68f) * MS * 0.5f);
        });
        gearSprite = MakeMask(MS, (u, v) =>
        {
            float d = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            float tooth = Mathf.Clamp01(Mathf.Sin(ang * 8f) * 2.5f + 0.5f);
            float ro = 0.70f + 0.22f * tooth;
            return Mathf.Min((ro - d) * MS * 0.5f, (d - 0.30f) * MS * 0.5f);
        });
        var poly = new Vector2[]
        {
            new Vector2(-0.85f,-0.55f), new Vector2(0.85f,-0.55f), new Vector2(0.85f,0.45f), new Vector2(0.42f,-0.05f),
            new Vector2(0f,0.75f), new Vector2(-0.42f,-0.05f), new Vector2(-0.85f,0.45f)
        };
        raysSprite = MakeMask(MS, (u, v) =>
        {
            float d = Mathf.Sqrt(u * u + v * v);
            float ang = Mathf.Atan2(v, u);
            return Mathf.Clamp01(Mathf.Sin(ang * 7f) * 18f) * Mathf.Clamp01((1f - d) * 2.5f);
        });
        crownSprite = MakeMask(MS, (u, v) => InPoly(poly, u, v) ? 1f : 0f);

        // home background: vertical blue gradient
        var gt = new Texture2D(2, 128, TextureFormat.RGBA32, false);
        gt.wrapMode = TextureWrapMode.Clamp; gt.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < 128; y++)
        {
            Color c = Color.Lerp(new Color(0.23f, 0.35f, 0.74f), new Color(0.35f, 0.50f, 0.88f), y / 127f);
            gt.SetPixel(0, y, c); gt.SetPixel(1, y, c);
        }
        gt.Apply();
        homeGradSprite = Sprite.Create(gt, new Rect(0, 0, 2, 128), new Vector2(0.5f, 0.5f), 1);

        // galaxy + other themes, painted with noise (no image files needed)
        themeSprites = new Sprite[Themes.Length];
        for (int i = 0; i < Themes.Length; i++) themeSprites[i] = MakeThemeSprite(i);
    }

    static bool InPoly(Vector2[] p, float x, float y)
    {
        bool inside = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > y) != (p[j].y > y) && x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                inside = !inside;
        return inside;
    }

    Sprite MakeMask(int S, System.Func<float, float, float> f)
    {
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp; tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                float a = Mathf.Clamp01(f(u, v));
                px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
    }

    // Rounded square. shaded = block look (lighter top, darker rim).
    Sprite MakeSprite(int S, float r, bool shaded, Vector4 border)
    {
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp; tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[S * S];
        float h = S / 2f;
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float qx = Mathf.Max(Mathf.Abs(x + 0.5f - h) - (h - r), 0f);
                float qy = Mathf.Max(Mathf.Abs(y + 0.5f - h) - (h - r), 0f);
                float d = Mathf.Sqrt(qx * qx + qy * qy) - r;
                float a = Mathf.Clamp01(0.5f - d);
                float v = 1f;
                if (shaded)
                {
                    v = Mathf.Lerp(0.80f, 1f, (y + 0.5f) / S);
                    bool inner = Mathf.Abs(x + 0.5f - h) < h - 10f && Mathf.Abs(y + 0.5f - h) < h - 10f;
                    if (!inner) v *= 0.88f;
                }
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                px[y * S + x] = new Color32(b, b, b, (byte)(a * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S, 0, SpriteMeshType.FullRect, border);
    }

    // Block Blast block: rounded square, dark thin outline, bright bevel (light top/left, darker bottom/right), smooth face.
    // Grey-scale; the piece colour is multiplied on top. A white gloss layer (MakeGlossSprite) is drawn over it.
    Sprite MakeBlockSprite()
    {
        const int S = 64;
        const int B = 9;        // bevel width in pixels
        const float r = 9f;     // rounded corners
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp; tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[S * S];
        float h = S / 2f;
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float qx = Mathf.Max(Mathf.Abs(x + 0.5f - h) - (h - r), 0f);
                float qy = Mathf.Max(Mathf.Abs(y + 0.5f - h) - (h - r), 0f);
                float d = Mathf.Sqrt(qx * qx + qy * qy) - r;
                float a = Mathf.Clamp01(0.5f - d);
                int dl = x, dr = S - 1 - x, db = y, dt = S - 1 - y;
                int m = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));
                float v;
                if (d > -2f) v = 0.62f;                     // thin darker outline
                else if (m < B)
                {
                    if (dt == m) v = 1.00f;                 // top: brightest
                    else if (dl == m) v = 0.94f;            // left: bright
                    else if (dr == m) v = 0.74f;            // right: darker
                    else v = 0.66f;                         // bottom: darkest
                }
                else v = Mathf.Lerp(0.84f, 0.92f, (y + 0.5f) / S);   // smooth face (a bit lighter at the top)
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                px[y * S + x] = new Color32(b, b, b, (byte)(a * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S, 0, SpriteMeshType.FullRect, Vector4.zero);
    }

    // White shine drawn on top of a block (the block colour can only be darkened, so the light parts come from here).
    Sprite MakeGlossSprite()
    {
        const int S = 64;
        const int B = 9;
        const float r = 9f;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp; tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[S * S];
        float h = S / 2f;
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float qx = Mathf.Max(Mathf.Abs(x + 0.5f - h) - (h - r), 0f);
                float qy = Mathf.Max(Mathf.Abs(y + 0.5f - h) - (h - r), 0f);
                float d = Mathf.Sqrt(qx * qx + qy * qy) - r;
                float mask = Mathf.Clamp01(0.5f - d);
                int dl = x, dr = S - 1 - x, db = y, dt = S - 1 - y;
                int m = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(db, dt));
                float al = 0f;
                if (d <= -2f)
                {
                    if (m < B)
                    {
                        if (dt == m) al = 0.42f;            // light top edge
                        else if (dl == m) al = 0.24f;       // light left edge
                    }
                    else if (y > S / 2) al = 0.14f * (y - S / 2) / (S / 2f);   // soft shine on the upper half
                    // small shiny spot, top-left
                    float ex = (x - 0.27f * S) / 6f, ey = (y - 0.76f * S) / 3.2f;
                    float e = 1f - (ex * ex + ey * ey);
                    if (e > 0f) al = Mathf.Max(al, 0.60f * Mathf.Clamp01(e * 2f));
                }
                px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(al * mask) * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S, 0, SpriteMeshType.FullRect, Vector4.zero);
    }

    static float Fbm(float x, float y)
    {
        return Mathf.PerlinNoise(x, y) * 0.55f
             + Mathf.PerlinNoise(x * 2.1f + 5.2f, y * 2.1f + 1.3f) * 0.30f
             + Mathf.PerlinNoise(x * 4.3f + 9.1f, y * 4.3f + 3.7f) * 0.15f;
    }

    Sprite MakeThemeSprite(int idx)
    {
        const int W = 96, H = 192;
        var th = Themes[idx];
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp; tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[W * H];
        float ox = idx * 37.1f;
        for (int y = 0; y < H; y++)
        {
            float v = y / (float)(H - 1);   // 0 bottom, 1 top
            Color baseC = v < 0.5f ? Color.Lerp(th.bot, th.mid, v * 2f) : Color.Lerp(th.mid, th.top, (v - 0.5f) * 2f);
            for (int x = 0; x < W; x++)
            {
                float u = x / (float)(W - 1);
                float n1 = Fbm(u * 2.2f + ox, v * 3.5f + ox * 0.3f);
                float n2 = Fbm(u * 3.0f + ox + 11f, v * 4.0f + 5f);
                Color c = Color.Lerp(baseC, th.nebA, Mathf.SmoothStep(0.45f, 0.85f, n1) * 0.55f * th.neb);
                c = Color.Lerp(c, th.nebB, Mathf.SmoothStep(0.5f, 0.9f, n2) * 0.40f * th.neb);
                px[y * W + x] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 255);
            }
        }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100);
    }

    SpriteRenderer MakeSpr(Transform parent, Sprite sp, Vector3 pos, Vector3 scale, Color col, int order)
    {
        var go = new GameObject("s");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sp; sr.color = col; sr.sortingOrder = order;
        return sr;
    }

    SpriteRenderer MakeSliced(Transform parent, Vector3 pos, Vector2 size, Color col, int order)
    {
        var sr = MakeSpr(parent, panelSprite, pos, Vector3.one, col, order);
        sr.drawMode = SpriteDrawMode.Sliced;
        sr.size = size;
        return sr;
    }

    SpriteRenderer MakeFullscreen(Transform parent, Color col, int order)
    {
        var sr = MakeSpr(parent, whiteSprite, Vector3.zero, Vector3.one * 30f, col, order);
        fullscreen.Add(sr);
        return sr;
    }

    class Gloss { public SpriteRenderer src, dst; }
    readonly List<Gloss> glosses = new List<Gloss>();

    SpriteRenderer NewCell(Transform parent, Color col, int order)
    {
        var sr = MakeSpr(parent, cellSprite, Vector3.zero, Vector3.one, col, order);
        var g = MakeSpr(sr.transform, glossSprite, Vector3.zero, Vector3.one, Color.white, order + 1);
        glosses.Add(new Gloss { src = sr, dst = g });
        return sr;
    }

    // the shine layer follows its block: visible, fading and sorting together with it
    void LateUpdate()
    {
        for (int i = glosses.Count - 1; i >= 0; i--)
        {
            var g = glosses[i];
            if (g.src == null || g.dst == null) { glosses.RemoveAt(i); continue; }
            g.dst.enabled = g.src.enabled;
            g.dst.sortingOrder = g.src.sortingOrder + 1;
            var c = g.dst.color; c.a = g.src.color.a; g.dst.color = c;
        }
    }

    Vector3 CellPos(int x, int y) { return new Vector3(origin.x + x, origin.y + y, 0f); }

    // ---------------------------------------------------------------- audio
    void BuildAudio()
    {
        sfxSrc = gameObject.AddComponent<AudioSource>(); sfxSrc.playOnAwake = false;
        voiceSrc = gameObject.AddComponent<AudioSource>(); voiceSrc.playOnAwake = false;
        musicSrc = gameObject.AddComponent<AudioSource>(); musicSrc.playOnAwake = false; musicSrc.loop = true; musicSrc.volume = MusicVolume;

        sPick = Tone(900f, 700f, 0.04f, 0.22f);
        sPlace = Tone(300f, 150f, 0.12f, 0.55f);
        sClick = new AudioClip[] { MakeClick(150f), MakeClick(175f), MakeClick(130f) };
        float[] pent = { 523.25f, 587.33f, 659.25f, 783.99f, 880f, 1046.5f, 1174.7f, 1318.5f };
        sPop = new AudioClip[8]; sDing = new AudioClip[8];
        for (int i = 0; i < 8; i++) { sPop[i] = MakePop(620f * Mathf.Pow(1.1225f, i)); sDing[i] = MakeDing(pent[i]); }
        sOver = Tone(420f, 110f, 0.70f, 0.40f);
        float[] notes = { 523f, 659f, 784f, 1047f, 1319f };
        sClear = new AudioClip[notes.Length];
        for (int i = 0; i < notes.Length; i++) sClear[i] = Tone(notes[i], notes[i] * 1.5f, 0.35f, 0.35f);

        // Voice lines live in Assets/Resources/Voice/ (cleared, excellent, great, good). Replace the files to change the voice.
        vCleared = Resources.Load<AudioClip>("Voice/cleared");
        vExcellent = Resources.Load<AudioClip>("Voice/excellent");
        vGreat = Resources.Load<AudioClip>("Voice/great");
        vGood = Resources.Load<AudioClip>("Voice/good");

        // Your own sounds (Assets/Resources/Audio): place, gameover, newbest, combo_01 ... combo_NN (higher number = bigger combo)
        sPlaceFile = Resources.Load<AudioClip>("Audio/place");
        sOverFile = Resources.Load<AudioClip>("Audio/gameover");
        sNewBestFile = Resources.Load<AudioClip>("Audio/newbest");
        for (int ci = 1; ci <= 30; ci++)
        {
            var cc = Resources.Load<AudioClip>("Audio/combo_" + ci.ToString("00"));
            if (cc == null) break;
            comboClips.Add(cc);
        }

        var customMusic = Resources.Load<AudioClip>("Music/bgm");   // drop your own song in Assets/Resources/Music/bgm.mp3 (or .wav / .ogg)
        musicSrc.clip = customMusic != null ? customMusic : MakeMusic();
        uiFont = Resources.Load<Font>("Fonts/LilitaOne-Regular");
        logoFont = Resources.Load<Font>("Fonts/TitanOne-Regular");
        if (musicOn) musicSrc.Play();
    }

    AudioClip Tone(float f0, float f1, float dur, float vol)
    {
        int rate = 44100, n = (int)(rate * dur);
        var data = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            phase += 2f * Mathf.PI * Mathf.Lerp(f0, f1, t) / rate;
            float env = Mathf.Min(1f, i / 200f) * (1f - t) * (1f - t);
            data[i] = Mathf.Sin(phase) * env * vol;
        }
        var clip = AudioClip.Create("tone", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // The "click" you hear when a block is dropped on the board (like Block Blast).
    AudioClip MakeClick(float f0)
    {
        int rate = 44100, n = (int)(rate * 0.12f);
        var data = new float[n];
        float phase = 0f, lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            lp += 0.35f * ((Random.value * 2f - 1f) - lp);                       // soft noise "tap"
            float tap = lp * Mathf.Exp(-t * 220f) * 0.9f;
            phase += 2f * Mathf.PI * (f0 * 0.55f + f0 * Mathf.Exp(-t * 55f)) / rate;   // short low thump
            float thump = Mathf.Sin(phase) * Mathf.Exp(-t * 34f) * 0.95f;
            float tick = Mathf.Sin(2f * Mathf.PI * 2300f * t) * Mathf.Exp(-t * 380f) * 0.22f;   // bright click on top
            data[i] = Mathf.Clamp(tap + thump + tick, -1f, 1f) * Mathf.Min(1f, i / 30f);
        }
        var clip = AudioClip.Create("click", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // bubbly "pop" used for the clearing cascade
    AudioClip MakePop(float f0)
    {
        int rate = 44100, n = (int)(rate * 0.09f);
        var d = new float[n];
        float ph = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            ph += 2f * Mathf.PI * f0 * (0.7f + 0.8f * Mathf.Clamp01(t * 25f)) / rate;
            d[i] = Mathf.Sin(ph) * Mathf.Exp(-t * 45f) * 0.8f * Mathf.Min(1f, i / 20f) + (Random.value * 2f - 1f) * Mathf.Exp(-t * 300f) * 0.2f;
        }
        var clip = AudioClip.Create("pop", n, 1, rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    // glassy bell note, climbs higher with each combo
    AudioClip MakeDing(float f)
    {
        int rate = 44100, n = (int)(rate * 0.55f);
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            float ph = 2f * Mathf.PI * f * t;
            float v = Mathf.Sin(ph) + 0.45f * Mathf.Sin(2f * ph) * Mathf.Exp(-t * 8f) + 0.2f * Mathf.Sin(3.01f * ph) * Mathf.Exp(-t * 12f);
            d[i] = v * Mathf.Exp(-t * 5.5f) * Mathf.Min(1f, i / 60f) * 0.5f;
        }
        var clip = AudioClip.Create("ding", n, 1, rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    void Schedule(float delay, AudioClip c, float vol)
    {
        schedT.Add(Time.time + delay); schedC.Add(c); schedV.Add(vol);
    }

    void PlayClearSounds(int lines)
    {
        if (comboClips.Count > 0)
        {
            // combo level 1 = normal clear; every extra line or streak step picks the next, bigger sound
            int level = Mathf.Max(1, combo + lines - 1);
            Play(comboClips[Mathf.Clamp(level - 1, 0, comboClips.Count - 1)], ComboVolume);
            return;
        }
        int step = Mathf.Clamp(combo - 1, 0, 6);
        int pops = Mathf.Min(8, 3 + lines * 2);
        for (int k = 0; k < pops; k++) Schedule(k * 0.045f, sPop[Mathf.Min(k / 2 + step, sPop.Length - 1)], 0.55f);
        Schedule(0.02f, sDing[Mathf.Min(step, sDing.Length - 1)], 0.6f);
        if (lines >= 2) Schedule(0.14f, sDing[Mathf.Min(step + 2, sDing.Length - 1)], 0.5f);
        if (lines >= 3) Schedule(0.26f, sDing[Mathf.Min(step + 4, sDing.Length - 1)], 0.5f);
    }

    void PlayClick()
    {
        if (!soundOn) return;
        if (sPlaceFile != null) sfxSrc.PlayOneShot(sPlaceFile, PlaceVolume);
        else if (sClick != null) sfxSrc.PlayOneShot(sClick[Random.Range(0, sClick.Length)], 1f);
    }

    // Calm lo-fi style loop: electric piano chords, soft bass, bell melody, light drums.
    AudioClip MakeMusic()
    {
        const int rate = 22050;
        float beat = 60f / 92f;
        int bars = 8;
        int n = (int)(bars * 4 * beat * rate);
        var d = new float[n];
        float[][] ch =
        {
            new[] { 261.63f, 329.63f, 392.00f, 493.88f },   // Cmaj7
            new[] { 220.00f, 261.63f, 329.63f, 392.00f },   // Am7
            new[] { 174.61f, 220.00f, 261.63f, 329.63f },   // Fmaj7
            new[] { 196.00f, 246.94f, 293.66f, 349.23f },   // G7
        };
        float[] roots = { 65.41f, 55.00f, 43.65f, 49.00f };
        // melody: bar, beat, Hz, length in beats
        float[,] mel =
        {
            {0,0,659.25f,1.5f},{0,1.5f,783.99f,0.5f},{0,2,880f,2f},
            {1,0,783.99f,1f},{1,1,659.25f,1f},{1,2.5f,587.33f,1.5f},
            {2,0,1046.5f,1.5f},{2,1.5f,880f,0.5f},{2,2,783.99f,2f},
            {3,0,659.25f,1f},{3,1,783.99f,1f},{3,2,880f,1f},{3,3,783.99f,1f},
            {4,0,880f,1.5f},{4,1.5f,783.99f,0.5f},{4,2,659.25f,2f},
            {5,0,783.99f,1f},{5,1,880f,1f},{5,2,1046.5f,2f},
            {6,0,493.88f,1.5f},{6,1.5f,587.33f,0.5f},{6,2,783.99f,2f},
            {7,0,880f,1f},{7,1,783.99f,1f},{7,2,659.25f,1f},{7,3,587.33f,1f},
        };

        void Ep(float start, float dur, float f, float vol)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Min(1f, t * 300f) * Mathf.Exp(-2.4f * t) * Mathf.Clamp01((dur - t) / 0.10f);
                float ph = 2f * Mathf.PI * f * t;
                float sm = Mathf.Sin(ph) + 0.45f * Mathf.Sin(2f * ph) * Mathf.Exp(-4f * t) + 0.18f * Mathf.Sin(3f * ph) * Mathf.Exp(-7f * t);
                d[(a + i) % n] += sm * env * vol;
            }
        }
        void Bass(float start, float dur, float f, float vol)
        {
            int a = (int)(start * rate), len = (int)(dur * rate);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-1.5f * t) * Mathf.Clamp01((dur - t) / 0.08f);
                float ph = 2f * Mathf.PI * f * t;
                d[(a + i) % n] += (Mathf.Sin(ph) + 0.3f * Mathf.Sin(2f * ph)) * env * vol;
            }
        }
        void Lead(float start, float dur, float f, float vol)
        {
            int a = (int)(start * rate), len = (int)(dur * rate * 1.6f);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Min(1f, t * 120f) * Mathf.Exp(-2.0f * t) * Mathf.Clamp01((dur * 1.6f - t) / 0.12f);
                float ph = 2f * Mathf.PI * f * t;
                d[(a + i) % n] += (Mathf.Sin(ph) + 0.22f * Mathf.Sin(2f * ph) + 0.08f * Mathf.Sin(3f * ph)) * env * vol;
            }
        }
        void Kick(float start, float vol)
        {
            int a = (int)(start * rate), len = (int)(0.22f * rate);
            float ph = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / rate;
                ph += 2f * Mathf.PI * (48f + 90f * Mathf.Exp(-t * 28f)) / rate;
                d[(a + i) % n] += Mathf.Sin(ph) * Mathf.Exp(-t * 16f) * vol;
            }
        }
        void Noise(float start, float len, float decay, float vol, bool bright)
        {
            int a = (int)(start * rate), cnt = (int)(len * rate);
            float prev = 0f, lp = 0f;
            for (int i = 0; i < cnt; i++)
            {
                float t = (float)i / rate;
                float x = Random.value * 2f - 1f;
                float y = bright ? (x - prev) : x;
                prev = x;
                lp += 0.6f * (y - lp);
                d[(a + i) % n] += lp * Mathf.Exp(-t * decay) * vol;
            }
        }

        for (int bar = 0; bar < bars; bar++)
        {
            int ci = bar / 2;
            float t0 = bar * 4f * beat;
            foreach (float hz in ch[ci])
            {
                Ep(t0, beat * 1.8f, hz, 0.055f);
                Ep(t0 + beat * 2.5f, beat * 1.3f, hz, 0.045f);
            }
            Bass(t0, beat * 2.2f, roots[ci], 0.22f);
            Bass(t0 + beat * 2.5f, beat * 1.3f, roots[ci] * (bar % 2 == 0 ? 1f : 1.5f), 0.16f);
            Kick(t0, 0.30f);
            Kick(t0 + beat * 2.5f, 0.22f);
            Noise(t0 + beat, 0.14f, 26f, 0.10f, false);        // soft clap
            Noise(t0 + beat * 3f, 0.14f, 26f, 0.10f, false);
            for (int h = 0; h < 8; h++)                          // hats
                Noise(t0 + h * beat * 0.5f, 0.05f, 90f, h % 2 == 1 ? 0.05f : 0.03f, true);
        }
        for (int m = 0; m < mel.GetLength(0); m++)
            Lead((mel[m, 0] * 4f + mel[m, 1]) * beat, mel[m, 3] * beat, mel[m, 2], 0.075f);

        float y1 = 0f, peak = 0.0001f;
        for (int i = 0; i < n; i++)    // gentle low-pass for a warm sound
        {
            y1 += 0.5f * (d[i] - y1);
            d[i] = y1;
            if (Mathf.Abs(y1) > peak) peak = Mathf.Abs(y1);
        }
        float g = 0.8f / peak;
        for (int i = 0; i < n; i++) d[i] *= g;

        var clip = AudioClip.Create("music", n, 1, rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    void Play(AudioClip c, float vol = 1f)
    {
        if (soundOn && c != null) sfxSrc.PlayOneShot(c, vol);
    }

    void Voice(AudioClip c)
    {
        if (!soundOn || c == null) return;
        voiceSrc.Stop();
        voiceSrc.PlayOneShot(c, VoiceVolume);
    }

    void SetSound(bool on) { soundOn = on; PlayerPrefs.SetInt("sound", on ? 1 : 0); }
    void SetMusic(bool on)
    {
        musicOn = on; PlayerPrefs.SetInt("music", on ? 1 : 0);
        if (on) { if (!musicSrc.isPlaying) musicSrc.Play(); } else musicSrc.Pause();
    }

    // ---------------------------------------------------------------- screens
    void BuildHome()
    {
        var t = homeRoot.transform;
        homeBg = MakeSpr(t, homeGradSprite, Vector3.zero, Vector3.one, Color.white, -100);

        // little bomb with a sparking fuse
        var bomb = new GameObject("Bomb");
        bomb.transform.SetParent(t, false);
        bomb.transform.position = new Vector3(0f, 5.9f, 0f);
        bomb.transform.localScale = Vector3.one * 0.9f;
        bombRoot = bomb.transform;
        MakeSpr(bombRoot, circleSprite, new Vector3(0.06f, -0.08f, 0f), Vector3.one * 2.0f, new Color(0f, 0f, 0.1f, 0.35f), 1);
        MakeSpr(bombRoot, circleSprite, Vector3.zero, Vector3.one * 2.0f, new Color(0.10f, 0.12f, 0.24f), 2);
        MakeSpr(bombRoot, circleSprite, new Vector3(-0.38f, 0.42f, 0f), Vector3.one * 0.55f, new Color(1f, 1f, 1f, 0.28f), 3);
        var neck = MakeSpr(bombRoot, cellSprite, new Vector3(0.48f, 0.98f, 0f), new Vector3(0.75f, 0.42f, 1f), new Color(0.24f, 0.27f, 0.42f), 2);
        neck.transform.localRotation = Quaternion.Euler(0, 0, -30f);
        var fuse = MakeSpr(bombRoot, cellSprite, new Vector3(0.80f, 1.38f, 0f), new Vector3(0.11f, 0.60f, 1f), new Color(0.85f, 0.70f, 0.45f), 2);
        fuse.transform.localRotation = Quaternion.Euler(0, 0, -35f);
        var tip = new GameObject("Tip");
        tip.transform.SetParent(bombRoot, false);
        tip.transform.localPosition = new Vector3(1.02f, 1.68f, 0f);
        fuseTip = tip.transform;
        sparkGlow = MakeSpr(fuseTip, circleSprite, Vector3.zero, Vector3.one * 0.6f, new Color(1f, 0.6f, 0.1f, 0.55f), 4);
        sparkCore = MakeSpr(fuseTip, circleSprite, Vector3.zero, Vector3.one * 0.3f, new Color(1f, 0.95f, 0.5f), 5);

        // the only menu button: Classic
        var b = CreateButton(t, "Classic", 1.0f, new Vector3(0f, -3.4f, 0f), new Vector2(7.4f, 1.9f), new Color(0.10f, 0.78f, 0.65f), 10, () => GoTo(ShowDifficulties));
        classicBtn = b;
        b.textDX = 0.7f;
        MakeSpr(b.t, ringSprite, new Vector3(-2.55f, 0f, 0f), Vector3.one * 0.85f, Color.white, 14);
        MakeSpr(b.t, ringSprite, new Vector3(-1.85f, 0f, 0f), Vector3.one * 0.85f, Color.white, 14);
    }

    // Home -> Classic -> "Difficulties": Easy / Normal / Hard
    void BuildDifficulties()
    {
        var t = diffRoot.transform;
        CreateButton(t, "Easy", 0.95f, new Vector3(0f, 1.0f, 0f), new Vector2(7.2f, 1.8f), new Color(0.22f, 0.78f, 0.30f), 10, () => GoTo(() => StartGame(0)));
        CreateButton(t, "Normal", 0.95f, new Vector3(0f, -1.2f, 0f), new Vector2(7.2f, 1.8f), new Color(0.98f, 0.62f, 0.12f), 10, () => GoTo(() => StartGame(1)));
        CreateButton(t, "Hard", 0.95f, new Vector3(0f, -3.4f, 0f), new Vector2(7.2f, 1.8f), new Color(0.92f, 0.25f, 0.28f), 10, () => GoTo(() => StartGame(2)));
        CreateButton(t, "Back", 0.7f, new Vector3(0f, -5.7f, 0f), new Vector2(3.6f, 1.3f), new Color(0.12f, 0.62f, 0.95f), 10, () => GoTo(ShowHome));
        diffRoot.SetActive(false);
    }

    void ShowDifficulties()
    {
        mode = Mode.Home;
        diffOpen = true;
        classicBtn.go.SetActive(false);
        diffRoot.SetActive(true);
    }

    void StartGame(int d)
    {
        difficulty = d;
        PlayerPrefs.SetInt("diff", d);
        hasGame = false;     // always a fresh game with the chosen difficulty
        ShowPlay();
    }

    void BuildPlay()
    {
        var t = playRoot.transform;
        origin = new Vector2(-(N - 1) / 2f, BoardCY - (N - 1) / 2f);

        bgA = MakeSpr(t, themeSprites[0], Vector3.zero, Vector3.one, Color.white, -100);
        bgB = MakeSpr(t, themeSprites[0], Vector3.zero, Vector3.one, new Color(1, 1, 1, 0), -99);

        for (int i = 0; i < 70; i++)   // twinkling stars
        {
            var s = new Star { phase = Random.value * 6.28f, speed = Random.Range(1f, 3f), size = Random.Range(0.05f, 0.16f) };
            s.sr = MakeSpr(t, circleSprite, new Vector3(Random.Range(-9f, 9f), Random.Range(-11f, 11f), 0f), Vector3.one * s.size, Color.white, -90);
            stars.Add(s);
        }

        MakeSliced(t, new Vector3(0f, BoardCY, 0f), new Vector2(N + 0.75f, N + 0.75f), new Color(0.19f, 0.28f, 0.60f), -1);   // rim
        MakeSliced(t, new Vector3(0f, BoardCY, 0f), new Vector2(N + 0.5f, N + 0.5f), new Color(0.11f, 0.16f, 0.38f), 0);   // recessed dark board
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
            {
                var bg = MakeSpr(t, tileSprite, Vector3.zero, Vector3.one, new Color(0.17f, 0.24f, 0.51f), 1);
                bg.transform.position = CellPos(x, y);
                bg.transform.localScale = Vector3.one * EmptyVis;
                cells[x, y] = NewCell(t, Color.white, 2);
                cells[x, y].enabled = false;
            }
        for (int i = 0; i < ghost.Length; i++)
        {
            ghost[i] = NewCell(t, Color.white, 3);
            ghost[i].enabled = false;
        }

        // HUD: crown (best) on the left, gear (settings) on the right
        // HUD like Block Blast: crown + best score (top left), gear (top right), big score in the middle
        MakeSpr(t, crownSprite, new Vector3(-4.28f, 7.30f, 0f), new Vector3(1.22f, 1.04f, 1f), new Color(0f, 0f, 0f, 0.30f), 4);
        MakeSpr(t, crownSprite, new Vector3(-4.28f, 7.38f, 0f), new Vector3(1.2f, 1.02f, 1f), new Color(0.14f, 0.24f, 0.58f), 5);
        var g = CreateIconButton(t, gearSprite, new Vector3(4.0f, 7.4f, 0f), new Vector2(1.35f, 1.35f), new Color(1f, 1f, 1f, 0.95f), 5, OpenSettings);
        g.playOnly = true;
        gearT = g.body.transform;
    }

    void BuildSettings()
    {
        var t = settingsRoot.transform;
        dimSettings = MakeFullscreen(t, new Color(0, 0, 0, 0.55f), 40);
        MakeSliced(t, new Vector3(0f, 0.12f, 0f), new Vector2(8.0f, 8.8f), new Color(0.28f, 0.24f, 0.60f), 41);       // soft darker rim
        MakeSliced(t, new Vector3(0f, 0.25f, 0f), new Vector2(7.8f, 8.6f), new Color(0.50f, 0.45f, 0.92f), 42);       // outer panel
        MakeSliced(t, new Vector3(0f, 0.05f, 0f), new Vector2(6.9f, 6.0f), new Color(0.22f, 0.19f, 0.50f), 43);       // inner panel
        for (int i = 0; i < 3; i++)
            MakeSpr(t, whiteSprite, new Vector3(0f, 1.15f - i * 1.5f, 0f), new Vector3(6.2f, 0.04f, 1f), new Color(0f, 0f, 0f, 0.25f), 44);

        var xb = CreateButton(t, "X", 1.0f, new Vector3(3.2f, 3.85f, 0f), new Vector2(1.0f, 1.0f), Color.white, 45, CloseSettings);
        foreach (var sr in xb.t.GetComponentsInChildren<SpriteRenderer>()) sr.enabled = false;   // just a white X, no button shape
        CreateToggle(t, new Vector3(2.2f, 1.9f, 0f), () => soundOn, SetSound, 45);
        CreateToggle(t, new Vector3(2.2f, 0.4f, 0f), () => musicOn, SetMusic, 45);
        CreateButton(t, "Back", 0.6f, new Vector3(1.9f, -1.1f, 0f), new Vector2(2.9f, 1.1f), new Color(0.12f, 0.62f, 0.95f), 45,
            () => GoTo(() => { CloseSettings(); ShowHome(); }));
        CreateButton(t, "Play", 0.6f, new Vector3(1.9f, -2.6f, 0f), new Vector2(2.9f, 1.1f), new Color(0.20f, 0.78f, 0.25f), 45,
            () => GoTo(() => { CloseSettings(); NewGame(); }));
        settingsRoot.SetActive(false);
    }

    void BuildOver()
    {
        var t = overRoot.transform;
        dimOver = MakeFullscreen(t, new Color(0.03f, 0.04f, 0.12f, 0f), 40);
        CreateButton(t, "PLAY AGAIN", 0.8f, new Vector3(0f, -2.0f, 0f), new Vector2(6.6f, 1.6f), new Color(0.20f, 0.74f, 0.25f), 44,
            () => GoTo(() => NewGame()));
        CreateButton(t, "HOME", 0.7f, new Vector3(0f, -4.0f, 0f), new Vector2(6.6f, 1.4f), new Color(0.12f, 0.62f, 0.95f), 44,
            () => GoTo(ShowHome));
        overRoot.SetActive(false);
    }

    void ShowHome()
    {
        mode = Mode.Home;
        diffOpen = false;
        classicBtn.go.SetActive(true);
        diffRoot.SetActive(false);
        homeRoot.SetActive(true);
        playRoot.SetActive(false);
        settingsRoot.SetActive(false);
        overRoot.SetActive(false);
        settingsOpen = false;
        drag = null;
        ClearFx();
        popups.Clear();
    }

    void ShowPlay()
    {
        mode = Mode.Play;
        homeRoot.SetActive(false);
        playRoot.SetActive(true);
        ClearFx();
        popups.Clear();
        if (!hasGame || gameOver) NewGame();   // otherwise: resume the game that was in progress
    }

    void OpenSettings()
    {
        if (settingsOpen || gameOver) return;
        settingsOpen = true;
        settingsRoot.SetActive(true);
        drag = null;
        gearSpin += 180f;
    }

    void CloseSettings()
    {
        settingsOpen = false;
        settingsRoot.SetActive(false);
    }

    void GoTo(System.Action act)
    {
        if (transitioning) return;
        pressedBtn = null;
        transitioning = true; fadeDir = 1; pendingAct = act;
    }

    void UpdateTransition(float dt)
    {
        if (!transitioning) return;
        fadeA += fadeDir * dt / 0.18f;
        if (fadeDir > 0 && fadeA >= 1f)
        {
            fadeA = 1f;
            var a = pendingAct; pendingAct = null;
            if (a != null) a();
            fadeDir = -1;
        }
        else if (fadeDir < 0 && fadeA <= 0f)
        {
            fadeA = 0f; transitioning = false;
        }
        fadeSR.color = new Color(0f, 0f, 0f, fadeA);
    }

    // ---------------------------------------------------------------- buttons
    Btn CreateButton(Transform parent, string text, float textSize, Vector3 pos, Vector2 size, Color col, int order, System.Action onClick)
    {
        var b = new Btn { size = size, text = text, textSize = textSize, onClick = onClick };
        var go = new GameObject("Btn");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        b.go = go; b.t = go.transform;
        MakeSliced(b.t, new Vector3(0f, -0.14f, 0f), size, new Color(col.r * 0.55f, col.g * 0.55f, col.b * 0.55f), order);   // darker lip underneath
        b.body = MakeSliced(b.t, Vector3.zero, size, col, order + 1);
        MakeSpr(b.t, plainSprite, new Vector3(0f, size.y * 0.24f, 0f), new Vector3(size.x - 0.5f, size.y * 0.26f, 1f), new Color(1f, 1f, 1f, 0.28f), order + 2);   // glossy shine
        btns.Add(b);
        return b;
    }

    Btn CreateIconButton(Transform parent, Sprite icon, Vector3 pos, Vector2 size, Color col, int order, System.Action onClick)
    {
        var b = new Btn { size = size, onClick = onClick };
        var go = new GameObject("IconBtn");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        b.go = go; b.t = go.transform;
        MakeSpr(b.t, icon, new Vector3(0.05f, -0.07f, 0f), Vector3.one * size.x, new Color(0f, 0f, 0f, 0.30f), order);   // soft shadow
        b.body = MakeSpr(b.t, icon, Vector3.zero, Vector3.one * size.x, col, order + 1);
        btns.Add(b);
        return b;
    }

    Btn CreateToggle(Transform parent, Vector3 pos, System.Func<bool> get, System.Action<bool> set, int order)
    {
        var b = new Btn { size = new Vector2(1.9f, 1.0f), getVal = get, isToggle = true };
        var go = new GameObject("Toggle");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        b.go = go; b.t = go.transform;
        MakeSliced(b.t, new Vector3(0f, -0.07f, 0f), b.size, new Color(0f, 0f, 0f, 0.30f), order);
        b.body = MakeSliced(b.t, Vector3.zero, b.size, Color.gray, order + 1);
        var kn = new GameObject("Knob");
        kn.transform.SetParent(b.t, false);
        MakeSpr(kn.transform, circleSprite, new Vector3(0.03f, -0.05f, 0f), Vector3.one * 0.74f, new Color(0f, 0f, 0f, 0.25f), order + 2);
        MakeSpr(kn.transform, circleSprite, Vector3.zero, Vector3.one * 0.74f, Color.white, order + 3);
        b.knob = kn.transform;
        b.onClick = () => set(!get());
        btns.Add(b);
        return b;
    }

    Btn HitBtn(Vector3 w)
    {
        for (int i = btns.Count - 1; i >= 0; i--)
        {
            var b = btns[i];
            if (!b.go.activeInHierarchy) continue;
            if (b.playOnly && (settingsOpen || gameOver)) continue;
            Vector3 p = b.t.position;
            if (Mathf.Abs(w.x - p.x) < b.size.x * 0.5f + 0.1f && Mathf.Abs(w.y - p.y) < b.size.y * 0.5f + 0.1f) return b;
        }
        return null;
    }

    void UpdateButtons(float dt)
    {
        float k = 1f - Mathf.Exp(-20f * dt);
        foreach (var b in btns)
        {
            if (!b.go.activeInHierarchy) continue;
            b.scale = Mathf.Lerp(b.scale, pressedBtn == b ? 0.92f : 1f, k);
            b.t.localScale = Vector3.one * b.scale;
            if (b.isToggle)
            {
                bool on = b.getVal();
                b.body.color = Color.Lerp(b.body.color, on ? new Color(0.30f, 0.80f, 0.40f) : new Color(0.45f, 0.43f, 0.55f), k);
                var kp = b.knob.localPosition;
                kp.x = Mathf.Lerp(kp.x, on ? 0.42f : -0.42f, k);
                b.knob.localPosition = kp;
            }
        }
        if (gearT != null)
        {
            gearSpin = Mathf.Lerp(gearSpin, 0f, 1f - Mathf.Exp(-5f * dt));
            gearT.localRotation = Quaternion.Euler(0f, 0f, gearSpin);
        }
    }

    // =====================================================================  SHAPES
    static void BuildShapes()
    {
        if (families != null) return;
        families = new List<List<Shape>>();
        famW = new List<float>();
        AddFamily("#", 0.6f);
        AddFamily("##", 1f);
        AddFamily("###", 1f);
        AddFamily("####", 0.7f);
        AddFamily("#####", 0.5f);
        AddFamily("##/##", 1.2f);
        AddFamily("###/###/###", 0.5f);
        AddFamily("###/###", 0.7f);
        AddFamily("#./##", 1.2f);
        AddFamily("#../#../###", 0.7f);
        AddFamily("#./#./##", 1f);
        AddFamily("###/.#.", 1f);
        AddFamily(".##/##.", 1f);
    }

    static void AddFamily(string def, float weight)
    {
        var pts = new List<Vector2Int>();
        string[] rows = def.Split('/');
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < rows[r].Length; c++)
                if (rows[r][c] == '#') pts.Add(new Vector2Int(c, rows.Length - 1 - r));

        var seen = new HashSet<string>();
        var list = new List<Shape>();
        for (int m = 0; m < 2; m++)
        {
            var cur = new List<Vector2Int>(pts);
            if (m == 1) for (int i = 0; i < cur.Count; i++) cur[i] = new Vector2Int(-cur[i].x, cur[i].y);
            for (int rot = 0; rot < 4; rot++)
            {
                var s = MakeShape(cur);
                if (seen.Add(Sig(s))) list.Add(s);
                for (int i = 0; i < cur.Count; i++) cur[i] = new Vector2Int(cur[i].y, -cur[i].x);
            }
        }
        families.Add(list);
        famW.Add(weight);
    }

    static Shape MakeShape(List<Vector2Int> pts)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (var p in pts)
        {
            if (p.x < minX) minX = p.x;
            if (p.y < minY) minY = p.y;
            if (p.x > maxX) maxX = p.x;
            if (p.y > maxY) maxY = p.y;
        }
        var arr = new List<Vector2Int>();
        foreach (var p in pts) arr.Add(new Vector2Int(p.x - minX, p.y - minY));
        arr.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        return new Shape { cells = arr.ToArray(), w = maxX - minX + 1, h = maxY - minY + 1 };
    }

    static string Sig(Shape s)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in s.cells) sb.Append(c.x).Append(',').Append(c.y).Append(';');
        return sb.ToString();
    }

    static Shape RandomShape()
    {
        float total = 0f;
        foreach (float w in famW) total += w;
        float r = Random.value * total;
        int f = 0;
        for (; f < famW.Count - 1; f++)
        {
            r -= famW[f];
            if (r <= 0f) break;
        }
        var list = families[f];
        return list[Random.Range(0, list.Count)];
    }

    // =====================================================================  GAME FLOW
    void NewGame()
    {
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++) { grid[x, y] = -1; popTime[x, y] = -10f; }
        for (int i = 0; i < TraySize; i++)
            if (tray[i] != null) { Destroy(tray[i].root.gameObject); tray[i] = null; }
        ClearFx();
        popups.Clear();
        score = 0; displayScoreF = 0f; combo = 0; missCount = 0; shake = 0f; flash = 0f;
        bestAtStart = best; announcedBest = false;
        gameOver = false; hasGame = true; drag = null;
        overRoot.SetActive(false);
        settingsRoot.SetActive(false); settingsOpen = false;
        themeIdx = 0; fadeTo = -1;
        bgA.sprite = themeSprites[0]; bgB.color = new Color(1, 1, 1, 0);
        NewTray();
        if (!AnyMove()) EndGame();
    }

    int nodeBudget;

    static void ClearFull(bool[,] o)
    {
        var rows = new bool[N]; var cols = new bool[N];
        for (int y = 0; y < N; y++)
        {
            bool full = true;
            for (int x = 0; x < N; x++) if (!o[x, y]) { full = false; break; }
            rows[y] = full;
        }
        for (int x = 0; x < N; x++)
        {
            bool full = true;
            for (int y = 0; y < N; y++) if (!o[x, y]) { full = false; break; }
            cols[x] = full;
        }
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
                if (rows[y] || cols[x]) o[x, y] = false;
    }

    // Can all three pieces be placed one after another (line clears included)?
    bool Solvable(bool[,] o, Shape[] sh, int used)
    {
        if (used == (1 << TraySize) - 1) return true;
        if (--nodeBudget < 0) return false;  // too complex to prove - treat as not safe and try another set
        for (int i = 0; i < TraySize; i++)
        {
            if ((used & (1 << i)) != 0) continue;
            var s = sh[i];
            for (int gx = 0; gx <= N - s.w; gx++)
                for (int gy = 0; gy <= N - s.h; gy++)
                {
                    bool ok = true;
                    foreach (var c in s.cells) if (o[gx + c.x, gy + c.y]) { ok = false; break; }
                    if (!ok) continue;
                    var n2 = (bool[,])o.Clone();
                    foreach (var c in s.cells) n2[gx + c.x, gy + c.y] = true;
                    ClearFull(n2);
                    if (Solvable(n2, sh, used | (1 << i))) return true;
                }
        }
        return false;
    }

    float FillRatio()
    {
        int c = 0;
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++) if (grid[x, y] >= 0) c++;
        return c / (float)(N * N);
    }

    // Picks a random shape for the chosen difficulty.
    //  Easy   = mostly small pieces (easy to place)
    //  Normal = plain Block Blast odds
    //  Hard   = a bit more big pieces (still always playable, never crazy)
    static Shape RandomShapeBiased(float fill, bool smallOnly)
    {
        var w = new float[famW.Count];
        float total = 0f;
        for (int f = 0; f < w.Length; f++)
        {
            int cellCount = families[f][0].cells.Length;
            float wt = famW[f];
            if (smallOnly) wt = cellCount <= 3 ? 1f : 0f;
            else if (difficulty == 0) wt *= Mathf.Exp(-1.2f * (cellCount - 3) * Mathf.Max(fill, 0.4f));
            else if (difficulty == 2) wt *= Mathf.Exp(0.22f * (cellCount - 3));
            w[f] = wt; total += wt;
        }
        float r = Random.value * total;
        int pick = 0;
        for (; pick < w.Length - 1; pick++)
        {
            r -= w[pick];
            if (r <= 0f) break;
        }
        var list = families[pick];
        return list[Random.Range(0, list.Count)];
    }

    // How many spots on the board can this piece go to?
    static int Mobility(bool[,] o, Shape s)
    {
        int count = 0;
        for (int gx = 0; gx <= N - s.w; gx++)
            for (int gy = 0; gy <= N - s.h; gy++)
            {
                bool ok = true;
                foreach (var c in s.cells) if (o[gx + c.x, gy + c.y]) { ok = false; break; }
                if (ok) count++;
            }
        return count;
    }

    // Can this piece complete a row or column somewhere?
    static bool CanClearLine(bool[,] o, Shape s)
    {
        for (int gx = 0; gx <= N - s.w; gx++)
            for (int gy = 0; gy <= N - s.h; gy++)
            {
                bool ok = true;
                foreach (var c in s.cells) if (o[gx + c.x, gy + c.y]) { ok = false; break; }
                if (!ok) continue;
                var n2 = (bool[,])o.Clone();
                foreach (var c in s.cells) n2[gx + c.x, gy + c.y] = true;
                for (int i = 0; i < N; i++)
                {
                    bool row = true, col = true;
                    for (int j = 0; j < N; j++) { if (!n2[j, i]) row = false; if (!n2[i, j]) col = false; }
                    if (row || col) return true;
                }
            }
        return false;
    }

    // A random shape that fits somewhere on the board RIGHT NOW (null if nothing fits).
    Shape RandomFittingShape()
    {
        var cands = new List<Shape>();
        var ws = new List<float>();
        float total = 0f;
        for (int f = 0; f < families.Count; f++)
            foreach (var sh in families[f])
                if (FitsAnywhere(sh))
                {
                    float w = famW[f] / families[f].Count;
                    cands.Add(sh); ws.Add(w); total += w;
                }
        if (cands.Count == 0) return null;
        float r = Random.value * total;
        for (int i = 0; i < cands.Count; i++)
        {
            r -= ws[i];
            if (r <= 0f) return cands[i];
        }
        return cands[cands.Count - 1];
    }

    int CountFitting()
    {
        int c = 0;
        foreach (var p in tray)
            if (p != null && FitsAnywhere(p.shape)) c++;
        return c;
    }

    // Block Blast style: 3 pieces are dealt together. A new set of 3 only appears once ALL 3 are placed.
    // The set is always playable: all 3 can be placed one after another on the current board.
    void NewTray()
    {
        for (int i = 0; i < TraySize; i++)
        {
            if (tray[i] != null) Destroy(tray[i].root.gameObject);
            tray[i] = null;
        }
        DealBatch();
    }

    // Looks at the board and picks ONE piece that really helps:
    //  1) a piece that exactly fills a trapped hole (e.g. a closed 3x3 gap gets a 3x3),
    //  2) else a piece that can complete a row or column,
    //  3) else any piece that fits somewhere.
    Shape PickHelpfulShape()
    {
        var visited = new bool[N, N];
        var cands = new List<Shape>();
        var wts = new List<float>();
        var region = new List<Vector2Int>();
        var inReg = new bool[N, N];
        for (int sx = 0; sx < N; sx++)
            for (int sy = 0; sy < N; sy++)
            {
                if (grid[sx, sy] >= 0 || visited[sx, sy]) continue;
                region.Clear();
                var q = new Queue<Vector2Int>();
                q.Enqueue(new Vector2Int(sx, sy)); visited[sx, sy] = true;
                while (q.Count > 0)
                {
                    var c = q.Dequeue(); region.Add(c);
                    int[] ddx = { 1, -1, 0, 0 }, ddy = { 0, 0, 1, -1 };
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = c.x + ddx[k], ny = c.y + ddy[k];
                        if (nx < 0 || ny < 0 || nx >= N || ny >= N || visited[nx, ny] || grid[nx, ny] >= 0) continue;
                        visited[nx, ny] = true; q.Enqueue(new Vector2Int(nx, ny));
                    }
                }
                if (region.Count > 9) continue;           // only closed-in pockets
                int minX = N, minY = N, maxX = -1, maxY = -1;
                System.Array.Clear(inReg, 0, inReg.Length);
                foreach (var c in region)
                {
                    inReg[c.x, c.y] = true;
                    if (c.x < minX) minX = c.x; if (c.y < minY) minY = c.y;
                    if (c.x > maxX) maxX = c.x; if (c.y > maxY) maxY = c.y;
                }
                int bw = maxX - minX + 1, bh = maxY - minY + 1;
                foreach (var fam in families)
                    foreach (var sh in fam)
                    {
                        if (sh.cells.Length != region.Count || sh.w != bw || sh.h != bh) continue;
                        bool match = true;
                        foreach (var c in sh.cells)
                            if (!inReg[c.x + minX, c.y + minY]) { match = false; break; }
                        if (match) { cands.Add(sh); wts.Add(region.Count); }
                    }
            }
        if (cands.Count > 0)
        {
            float tot = 0f; foreach (float w in wts) tot += w;
            float r = Random.value * tot;
            for (int i = 0; i < cands.Count; i++) { r -= wts[i]; if (r <= 0f) return cands[i]; }
            return cands[cands.Count - 1];
        }

        var o = new bool[N, N];
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++) o[x, y] = grid[x, y] >= 0;
        var lines = new List<Shape>();
        foreach (var fam in families)
            foreach (var sh in fam)
                if (CanClearLine(o, sh)) lines.Add(sh);
        if (lines.Count > 0) return lines[Random.Range(0, lines.Count)];

        return RandomFittingShape() ?? RandomShape();
    }

    // Can these pieces be placed in exactly this order (line clears included)?
    bool SolvableInOrder(bool[,] o, Shape[] sh, int[] order, int idx)
    {
        if (idx == order.Length) return true;
        if (--nodeBudget < 0) return false;
        var s = sh[order[idx]];
        for (int gx = 0; gx <= N - s.w; gx++)
            for (int gy = 0; gy <= N - s.h; gy++)
            {
                bool ok = true;
                foreach (var c in s.cells) if (o[gx + c.x, gy + c.y]) { ok = false; break; }
                if (!ok) continue;
                var n2 = (bool[,])o.Clone();
                foreach (var c in s.cells) n2[gx + c.x, gy + c.y] = true;
                ClearFull(n2);
                if (SolvableInOrder(n2, sh, order, idx + 1)) return true;
            }
        return false;
    }

    static readonly int[][] Orders =
    {
        new[] {0,1,2}, new[] {0,2,1}, new[] {1,0,2}, new[] {1,2,0}, new[] {2,0,1}, new[] {2,1,0}
    };

    // How safe is this set? Higher = safer. (0 = not playable)
    //  - in how many of the 6 possible orders can all 3 be placed? (you can place them in any order)
    //  - how many free spots does the most stuck piece have?
    //  - can something clear a line?
    int SetSafety(bool[,] o, Shape[] sh)
    {
        int orders = 0;
        foreach (var ord in Orders)
        {
            nodeBudget = 700;
            if (SolvableInOrder(o, sh, ord, 0)) orders++;
        }
        if (orders == 0) return 0;
        int minMob = 99; bool clear = false;
        foreach (var x in sh)
        {
            minMob = Mathf.Min(minMob, Mobility(o, x));
            if (CanClearLine(o, x)) clear = true;
        }
        return orders * 10 + Mathf.Min(minMob, 12) + (clear ? 6 : 0);
    }

    // Block Blast style set of 3 (the "smart" dealer):
    //  - ONE piece is chosen from what the board needs (PickHelpfulShape)
    //  - the other two are random for the difficulty, many sets are tried
    //  - the set must be playable, and the SAFEST of the tried sets is dealt
    //    (Easy tries the most, Normal a good amount, Hard only takes the first playable one)
    //  - when the board gets crowded it deals smaller pieces
    void DealBatch()
    {
        float fill = FillRatio();
        var o = new bool[N, N];
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++) o[x, y] = grid[x, y] >= 0;

        int want = difficulty == 0 ? 14 : difficulty == 1 ? 9 : 1;   // how many playable sets to compare
        Shape[] best = null; int bestScore = -1; int evaluated = 0;
        var sh = new Shape[TraySize];
        for (int attempt = 0; attempt < 45 && evaluated < want; attempt++)
        {
            Shape help = PickHelpfulShape();
            bool small = attempt >= 22 || (fill > 0.72f && difficulty < 2 && attempt % 2 == 0);
            int helpSlot = Random.Range(0, TraySize);
            for (int i = 0; i < TraySize; i++)
                sh[i] = i == helpSlot ? help : RandomShapeBiased(fill, small);
            nodeBudget = 1500;
            if (!Solvable(o, sh, 0)) continue;
            evaluated++;
            int sc = SetSafety(o, sh);
            if (sc > bestScore) { bestScore = sc; best = (Shape[])sh.Clone(); }
        }
        if (best == null)   // very crowded board: the smallest pieces that fit
        {
            best = new Shape[TraySize];
            for (int i = 0; i < TraySize; i++) best[i] = RandomFittingShape() ?? RandomShapeBiased(fill, true);
        }

        for (int i = 0; i < TraySize; i++)
            tray[i] = MakePiece(best[i], Random.Range(0, Palette.Length), i);
    }

    bool TrayEmpty()
    {
        foreach (var p in tray) if (p != null) return false;
        return true;
    }

    Piece MakePiece(Shape s, int color, int slot)
    {
        var p = new Piece { shape = s, color = color, slot = slot };
        var go = new GameObject("Piece");
        go.transform.SetParent(playRoot.transform, false);
        p.root = go.transform;
        p.srs = new SpriteRenderer[s.cells.Length];
        for (int i = 0; i < s.cells.Length; i++)
        {
            var sr = NewCell(p.root, Palette[color], 6);
            sr.transform.localPosition = new Vector3(s.cells[i].x - (s.w - 1) / 2f, s.cells[i].y - (s.h - 1) / 2f, 0f);
            sr.transform.localScale = Vector3.one * CellVis;
            p.srs[i] = sr;
        }
        p.home = new Vector3((slot - (TraySize - 1) / 2f) * SlotDX, TrayY, 0f);
        p.pos = p.home + Vector3.down * 2.5f;   // slides up into the tray
        p.scale = 0f;
        p.root.position = p.pos;
        p.root.localScale = Vector3.zero;
        return p;
    }

    bool CanPlace(Shape s, int gx, int gy)
    {
        foreach (var c in s.cells)
        {
            int x = gx + c.x, y = gy + c.y;
            if (x < 0 || y < 0 || x >= N || y >= N || grid[x, y] >= 0) return false;
        }
        return true;
    }

    bool FitsAnywhere(Shape s)
    {
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
                if (CanPlace(s, x, y)) return true;
        return false;
    }

    bool AnyMove()
    {
        foreach (var p in tray)
            if (p != null && FitsAnywhere(p.shape)) return true;
        return false;
    }

    bool BoardEmpty()
    {
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
                if (grid[x, y] >= 0) return false;
        return true;
    }

    bool CanPlayInput() { return mode == Mode.Play && !settingsOpen && !gameOver && !transitioning; }

    void PickPiece(Vector3 w)
    {
        for (int i = 0; i < TraySize; i++)
        {
            var p = tray[i];
            if (p == null) continue;
            if (Mathf.Abs(w.x - p.home.x) < SlotDX * 0.5f && Mathf.Abs(w.y - p.home.y) < 1.9f)
            {
                drag = p;
                SetOrder(p, 20);
                Play(sPick, 0.35f);
                return;
            }
        }
    }

    void ReleasePiece()
    {
        if (drag == null) return;
        UpdateGhost();
        var p = drag;
        drag = null;
        if (ghostValid) Place(p);
        else SetOrder(p, 6);   // not a valid spot: it floats back to the tray
    }

    void SetOrder(Piece p, int order)
    {
        foreach (var sr in p.srs) sr.sortingOrder = order;
    }

    void Place(Piece p)
    {
        var s = p.shape;
        int gx = ghostX, gy = ghostY;
        tray[p.slot] = null;
        Destroy(p.root.gameObject);
        PlayClick();

        foreach (var c in s.cells)
        {
            grid[gx + c.x, gy + c.y] = p.color;
            popTime[gx + c.x, gy + c.y] = Time.time;
        }
        int gain = s.cells.Length * 10;
        Vector2 center = new Vector2(gx + (s.w - 1) / 2f, gy + (s.h - 1) / 2f);

        // find every full row and column
        var mark = new bool[N, N];
        int lines = 0;
        for (int y = 0; y < N; y++)
        {
            bool full = true;
            for (int x = 0; x < N; x++) if (grid[x, y] < 0) { full = false; break; }
            if (full) { lines++; for (int x = 0; x < N; x++) mark[x, y] = true; }
        }
        for (int x = 0; x < N; x++)
        {
            bool full = true;
            for (int y = 0; y < N; y++) if (grid[x, y] < 0) { full = false; break; }
            if (full) { lines++; for (int y = 0; y < N; y++) mark[x, y] = true; }
        }

        if (lines > 0)
        {
            combo++;
            missCount = 0;
            // the longer the combo, the more each clear is worth: x1, x2.5, x4.5, x7 ... (combo * (1 + 0.25 * (combo - 1)))
            gain += Mathf.RoundToInt(100f * lines * lines * combo * (1f + 0.25f * (combo - 1)));
            // clear every marked block, sweeping outward from where the piece landed
            for (int x = 0; x < N; x++)
                for (int y = 0; y < N; y++)
                    if (mark[x, y])
                    {
                        float delay = Vector2.Distance(center, new Vector2(x, y)) * 0.035f;
                        SpawnClearFx(x, y, grid[x, y], delay);
                        grid[x, y] = -1;
                    }
            PlayClearSounds(lines);

            int big = lines + combo - 1;
            Vector3 textPos = new Vector3(0f, BoardCY + 0.9f, 0f);
            if (BoardEmpty())
            {
                // CLEARED bonus: 1,500 + 10% of your current score (rounded to 100s), so it grows as you score more
                gain += 1500 + Mathf.RoundToInt(score * 0.10f / 100f) * 100;
                ShowCleared();
            }
            else if (big >= 4) { AddPopup("Excellent!", textPos, 1.5f, new Color(1f, 0.85f, 0.25f), false); Voice(vExcellent); }
            else if (big == 3) { AddPopup("Great!", textPos, 1.4f, new Color(0.5f, 1f, 0.6f), false); Voice(vGreat); }
            else if (big == 2) { AddPopup("Good!", textPos, 1.3f, new Color(0.6f, 0.9f, 1f), false); Voice(vGood); }
            if (combo >= 2) AddPopup("Combo x" + combo, new Vector3(0f, BoardCY - 0.4f, 0f), 0.8f, Color.white, false);
        }
        else
        {
            missCount++;
            if (missCount >= 3) combo = 0;   // the combo survives up to 2 placements without a clear
        }

        score += gain;
        scorePulse = 1f;
        if (score > best)
        {
            best = score;
            PlayerPrefs.SetInt("best", best);
            if (!announcedBest && bestAtStart > 0)
            {
                announcedBest = true;
                Play(sNewBestFile, EndVolume);
                AddPopup("New Best!", new Vector3(0f, BoardCY + 2.4f, 0f), 1.0f, new Color(1f, 0.85f, 0.3f), false);
            }
        }
        CheckTheme();
        if (!tutorialSeen) { tutorialSeen = true; PlayerPrefs.SetInt("tut", 1); }

        if (TrayEmpty()) DealBatch();   // only when all 3 pieces are used
        if (!AnyMove()) EndGame();
    }

    // Whole board cleared: big CLEARED pop + voice + burst of light + confetti.
    void ShowCleared()
    {
        AddPopup("CLEARED", new Vector3(0f, BoardCY + 0.3f, 0f), 1.9f, Color.white, true);
        Voice(vCleared);
        Play(sClear[4], 0.8f);
        flash = 0.45f;
        shake = 0.15f;
        Vector3 c = new Vector3(0f, BoardCY, 0f);
        SpawnRing(c, 0f, new Color(1f, 1f, 1f), 11f);
        SpawnRing(c, 0.12f, new Color(1f, 0.85f, 0.4f), 9f);
        for (int i = 0; i < 44; i++)
        {
            Color col = Random.value < 0.25f ? Color.white : Palette[Random.Range(0, Palette.Length)];
            SpawnParticle(c + new Vector3(Random.Range(-3f, 3f), Random.Range(-1f, 2f), 0f), col, 2f, 8f, 3f, 1.5f, 0.15f, 0.30f, 7f);
        }
    }

    void EndGame()
    {
        gameOver = true;
        overStart = Time.time;
        drag = null;
        PlayerPrefs.Save();
        Play(sOverFile != null ? sOverFile : sOver, EndVolume);
    }

    void AddPopup(string text, Vector3 world, float size, Color col, bool big)
    {
        popups.Add(new Popup { text = text, world = world, size = size, col = col, big = big, t0 = Time.time, dur = big ? 2.0f : 1.2f });
    }

    void CheckTheme()
    {
        int t = (score / ThemeStep) % Themes.Length;
        if (t != themeIdx && fadeTo < 0)
        {
            fadeTo = t; themeT = 0f;
            bgB.sprite = themeSprites[t];
            AddPopup("New Theme!", new Vector3(0f, BoardCY + 2.4f, 0f), 1.0f, Color.white, false);
            Play(sClear[3], 0.6f);
        }
    }

    // =====================================================================  EFFECTS
    void ClearFx()
    {
        foreach (var f in fxs) if (f.sr != null) Destroy(f.sr.gameObject);
        fxs.Clear();
    }

    void SpawnClearFx(int x, int y, int color, float delay)
    {
        var sr = NewCell(transform, Palette[color], 8);
        sr.transform.position = CellPos(x, y);
        sr.transform.localScale = Vector3.one * CellVis;
        fxs.Add(new Fx
        {
            sr = sr, col = Palette[color], t0 = Time.time + delay, dur = 0.4f, kind = 0,
            spin = (Random.value < 0.5f ? -1f : 1f) * Random.Range(60f, 160f)
        });
    }

    void SpawnParticle(Vector3 pos, Color col, float spMin, float spMax, float up, float dur, float sizeMin, float sizeMax, float grav)
    {
        var sr = MakeSpr(transform, plainSprite, Vector3.zero, Vector3.one, col, 9);
        float ang = Random.Range(0f, Mathf.PI * 2f), sp = Random.Range(spMin, spMax);
        float size = Random.Range(sizeMin, sizeMax);
        sr.transform.position = pos;
        sr.transform.localScale = Vector3.one * size;
        fxs.Add(new Fx
        {
            sr = sr, col = col, t0 = Time.time, dur = dur * Random.Range(0.8f, 1.25f), kind = 1, pos = pos, grav = grav,
            vel = new Vector3(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp + up, 0f),
            spin = Random.Range(-300f, 300f), size = size
        });
    }

    void SpawnRing(Vector3 pos, float delay, Color col, float maxScale)
    {
        var sr = MakeSpr(transform, ringSprite, pos, Vector3.zero, col, 7);
        fxs.Add(new Fx { sr = sr, col = col, t0 = Time.time + delay, dur = 0.9f, kind = 2, size = maxScale });
    }

    void UpdateFx(float dt)
    {
        for (int i = fxs.Count - 1; i >= 0; i--)
        {
            var f = fxs[i];
            float t = Time.time - f.t0;
            if (f.kind == 0)
            {
                if (t < 0f) continue;   // waiting for its turn in the sweep
                if (!f.burst)
                {
                    f.burst = true;
                    Vector3 p = f.sr.transform.position;
                    for (int k = 0; k < 3; k++) SpawnParticle(p, f.col, 1.5f, 4f, 1.5f, 0.55f, 0.12f, 0.26f, 9f);
                }
                float u = t / f.dur;
                if (u >= 1f) { Destroy(f.sr.gameObject); fxs.RemoveAt(i); continue; }
                float sc = u < 0.2f ? Mathf.Lerp(1f, 1.25f, u / 0.2f) : Mathf.Lerp(1.25f, 0f, (u - 0.2f) / 0.8f);
                f.sr.color = Color.Lerp(Color.white, f.col, Mathf.Clamp01(u * 2.5f));
                f.sr.transform.localScale = Vector3.one * CellVis * sc;
                f.sr.transform.rotation = Quaternion.Euler(0f, 0f, f.spin * u);
            }
            else if (f.kind == 1)
            {
                float u = t / f.dur;
                if (u >= 1f) { Destroy(f.sr.gameObject); fxs.RemoveAt(i); continue; }
                f.vel += Vector3.down * f.grav * dt;
                f.pos += f.vel * dt;
                f.sr.transform.position = f.pos;
                f.sr.transform.rotation = Quaternion.Euler(0f, 0f, f.spin * t);
                f.sr.transform.localScale = Vector3.one * f.size * (1f - u);
                var c = f.col; c.a = 1f - u;
                f.sr.color = c;
            }
            else
            {
                if (t < 0f) continue;
                float u = t / f.dur;
                if (u >= 1f) { Destroy(f.sr.gameObject); fxs.RemoveAt(i); continue; }
                float e = 1f - (1f - u) * (1f - u) * (1f - u);
                f.sr.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, f.size, e);
                var c = f.col; c.a = 0.8f * (1f - u);
                f.sr.color = c;
            }
        }
    }

    // =====================================================================  UPDATE
    void Update()
    {
        float dt = Time.deltaTime;

        ApplyViewport();
        float aspect = cam.aspect;
        cam.orthographicSize = Mathf.Max(8f, 5.3f / aspect);
        shake *= Mathf.Exp(-9f * dt);
        if (shake < 0.002f) shake = 0f;
        Vector2 o = shake > 0f ? Random.insideUnitCircle * shake : Vector2.zero;
        cam.transform.position = camBase + new Vector3(o.x, o.y, 0f);

        for (int si = schedT.Count - 1; si >= 0; si--)   // play scheduled sounds
            if (Time.time >= schedT[si])
            {
                Play(schedC[si], schedV[si]);
                schedT.RemoveAt(si); schedC.RemoveAt(si); schedV.RemoveAt(si);
            }
        if (musicOn && musicSrc.clip != null && !musicSrc.isPlaying) musicSrc.Play();   // keep the music looping forever
        UpdateTransition(dt);
        FitBackgrounds();
        UpdateButtons(dt);
        UpdateFx(dt);

        flash = Mathf.Max(0f, flash - dt * 1.6f);
        flashSR.color = new Color(1f, 1f, 1f, flash);

        if (mode == Mode.Home) UpdateHome(dt);
        else UpdatePlay(dt);
    }

    // Keeps the game in a phone-shaped box in the middle of the screen (black bars on an iPad).
    void ApplyViewport()
    {
        float sa = (float)Screen.width / Mathf.Max(1, Screen.height);
        Rect r;
        if (sa > PhoneAspect) { float w = PhoneAspect / sa; r = new Rect((1f - w) / 2f, 0f, w, 1f); }
        else { float h = sa / PhoneAspect; r = new Rect(0f, (1f - h) / 2f, 1f, h); }
        cam.rect = r;
    }

    void FitBackgrounds()
    {
        float h = 2f * cam.orthographicSize + 1f;
        float w = h * cam.aspect + 1f;
        foreach (var sr in fullscreen) sr.transform.localScale = new Vector3(w, h, 1f);
        homeBg.transform.localScale = new Vector3(w / 2f, h / 128f, 1f);
        Vector3 s = new Vector3(w / 0.96f, h / 1.92f, 1f);
        bgA.transform.localScale = s;
        bgB.transform.localScale = s;
    }

    void UpdateHome(float dt)
    {
        float t = Time.time;
        bombRoot.position = new Vector3(0f, 5.9f + Mathf.Sin(t * 2f) * 0.12f, 0f);
        bombRoot.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.5f) * 4f);
        float pulse = 0.5f + 0.5f * Mathf.Sin(t * 14f);
        sparkGlow.transform.localScale = Vector3.one * (0.5f + 0.25f * pulse);
        sparkCore.transform.localScale = Vector3.one * (0.26f + 0.1f * pulse);
        sparkTimer -= dt;
        if (sparkTimer <= 0f)
        {
            sparkTimer = 0.06f;
            SpawnParticle(fuseTip.position, new Color(1f, Random.Range(0.6f, 0.95f), 0.25f), 0.6f, 2.2f, 1.2f, 0.5f, 0.06f, 0.14f, 3f);
        }
    }

    void UpdatePlay(float dt)
    {
        UpdatePieces(dt);
        UpdateGhost();
        UpdateBoard();
        UpdateTheme(dt);

        float starVis = (themeIdx != 0 || fadeTo >= 0) ? 1f : 0f;   // clean blue background has no stars
        foreach (var s in stars)
        {
            float a = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(Time.time * s.speed + s.phase));
            s.sr.color = new Color(1f, 1f, 1f, a * starVis);
            s.sr.transform.localScale = Vector3.one * s.size * (0.8f + 0.4f * a);
        }

        scorePulse = Mathf.Max(0f, scorePulse - dt * 3f);
        displayScoreF = Mathf.MoveTowards(displayScoreF, score, Mathf.Max(25f, Mathf.Abs(score - displayScoreF) * 5f) * dt);
        for (int i = popups.Count - 1; i >= 0; i--)
            if (Time.time - popups[i].t0 > popups[i].dur) popups.RemoveAt(i);

        if (gameOver)
        {
            if (!overRoot.activeSelf && Time.time - overStart > 0.6f) overRoot.SetActive(true);
            float f = Mathf.Clamp01((Time.time - overStart - 0.6f) / 0.4f);
            dimOver.color = new Color(0.03f, 0.04f, 0.12f, 0.78f * f);
        }
    }

    void UpdateTheme(float dt)
    {
        if (fadeTo < 0) return;
        themeT += dt / 1.6f;
        bgB.color = new Color(1f, 1f, 1f, Mathf.Clamp01(themeT));
        if (themeT >= 1f)
        {
            bgA.sprite = themeSprites[fadeTo];
            themeIdx = fadeTo;
            fadeTo = -1;
            bgB.color = new Color(1f, 1f, 1f, 0f);
        }
    }

    void UpdatePieces(float dt)
    {
        float k = 1f - Mathf.Exp(-16f * dt);
        for (int i = 0; i < TraySize; i++)
        {
            var p = tray[i];
            if (p == null) continue;
            Vector3 target;
            float ts;
            if (p == drag) { target = pointer + Vector3.up * DragLift; ts = 1f; }
            else
            {
                target = p.home;
                ts = TrayScale;
            }
            p.pos = p == drag ? target : Vector3.Lerp(p.pos, target, k);          // glued to the finger
            p.scale = Mathf.Lerp(p.scale, ts, p == drag ? 1f - Mathf.Exp(-40f * dt) : k);
            p.root.position = p.pos;
            p.root.localScale = Vector3.one * p.scale;
        }
    }

    // Shows where the dragged piece would land and which lines it would complete.
    void UpdateGhost()
    {
        ghostValid = false;
        System.Array.Clear(hot, 0, hot.Length);
        foreach (var g in ghost) g.enabled = false;
        if (drag == null) return;

        var s = drag.shape;
        Vector3 t = pointer + Vector3.up * DragLift;
        float fx = t.x - (s.w - 1) / 2f - origin.x;
        float fy = t.y - (s.h - 1) / 2f - origin.y;
        int cx0 = Mathf.RoundToInt(fx), cy0 = Mathf.RoundToInt(fy);
        int gx = -1, gy = -1;
        float bd = 1.35f;
        for (int ddx = -1; ddx <= 1; ddx++)          // snap to the nearest spot where it fits
            for (int ddy = -1; ddy <= 1; ddy++)
            {
                int tx = cx0 + ddx, ty = cy0 + ddy;
                if (!CanPlace(s, tx, ty)) continue;
                float dd = Vector2.Distance(new Vector2(fx, fy), new Vector2(tx, ty));
                if (dd < bd) { bd = dd; gx = tx; gy = ty; }
            }
        if (gx < 0) return;
        ghostValid = true; ghostX = gx; ghostY = gy;

        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++) occ[x, y] = grid[x, y] >= 0;
        foreach (var c in s.cells) occ[gx + c.x, gy + c.y] = true;
        for (int y = 0; y < N; y++)
        {
            bool full = true;
            for (int x = 0; x < N; x++) if (!occ[x, y]) { full = false; break; }
            if (full) for (int x = 0; x < N; x++) hot[x, y] = true;
        }
        for (int x = 0; x < N; x++)
        {
            bool full = true;
            for (int y = 0; y < N; y++) if (!occ[x, y]) { full = false; break; }
            if (full) for (int y = 0; y < N; y++) hot[x, y] = true;
        }

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 10f);
        for (int i = 0; i < s.cells.Length; i++)
        {
            int cx = gx + s.cells[i].x, cy = gy + s.cells[i].y;
            var gh = ghost[i];
            gh.enabled = true;
            gh.transform.position = CellPos(cx, cy);
            gh.transform.localScale = Vector3.one * CellVis;
            Color col = Palette[drag.color];
            col.a = 0.55f;
            if (hot[cx, cy]) { col = Color.Lerp(col, Color.white, 0.2f + 0.25f * pulse); col.a = 0.9f; }
            gh.color = col;
        }
    }

    void UpdateBoard()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 10f);
        for (int x = 0; x < N; x++)
            for (int y = 0; y < N; y++)
            {
                var sr = cells[x, y];
                int g = grid[x, y];
                if (g < 0) { sr.enabled = false; continue; }
                sr.enabled = true;
                Color c = Palette[g];
                if (hot[x, y] && drag != null) c = Color.Lerp(c, Color.Lerp(Palette[drag.color], Color.white, 0.2f + 0.25f * pulse), 0.85f);
                if (gameOver)
                {
                    float ov = Mathf.Clamp01((Time.time - overStart - ((N - 1 - y) * N + x) * 0.012f) / 0.2f);
                    if (ov > 0f) c = Color.Lerp(c, new Color(0.74f, 0.76f, 0.82f), ov);
                }
                sr.color = c;
                float s = 1f;   // placed blocks appear instantly (no pop animation)
                if (hot[x, y]) s *= 1f + 0.04f * pulse;
                sr.transform.position = CellPos(x, y);
                sr.transform.localScale = Vector3.one * CellVis * s;
            }
    }

    static float EaseOutBack(float t)
    {
        t = Mathf.Clamp01(t);
        const float c1 = 1.70158f, c3 = c1 + 1f;
        t -= 1f;
        return 1f + c3 * t * t * t + c1 * t * t;
    }

    // =====================================================================  INPUT + TEXT (IMGUI: touch and mouse)
    Vector3 EventToWorld(Vector2 mp)
    {
        float ppp = 1f;
        var w = cam.ScreenToWorldPoint(new Vector3(mp.x * ppp, Screen.height - mp.y * ppp, 0f));
        w.z = 0f;
        return w;
    }

    Vector2 ToGui(Vector3 w)
    {
        var s = cam.WorldToScreenPoint(w);
        float ppp = 1f;
        return new Vector2(s.x / ppp, (Screen.height - s.y) / ppp);
    }

    static readonly float[] DX = { 1f, 0.866f, 0.5f, 0f, -0.5f, -0.866f, -1f, -0.866f, -0.5f, 0f, 0.5f, 0.866f };
    static readonly float[] DY = { 0f, 0.5f, 0.866f, 1f, 0.866f, 0.5f, 0f, -0.5f, -0.866f, -1f, -0.866f, -0.5f };

    // Soft drop shadow like Block Blast. If outline > 0 the text gets a dark outline in its own colour (big pop-up words).
    void Txt(string s, Vector3 world, float size, Color c, float alpha = 1f, TextAnchor anchor = TextAnchor.MiddleCenter, float outline = 0f, bool italic = false)
    {
        Vector2 g = ToGui(world);
        int fs = Mathf.Max(8, Mathf.RoundToInt(size * unit));
        var st = italic ? labelI : label;
        st.fontSize = fs;
        st.alignment = anchor;
        float w = unit * 14f;
        float rx = anchor == TextAnchor.MiddleLeft ? g.x : (anchor == TextAnchor.MiddleRight ? g.x - w : g.x - w / 2f);
        var r = new Rect(rx, g.y - fs, w, fs * 2f);
        if (outline > 0f)
        {
            float o = outline * fs;
            st.normal.textColor = new Color(c.r * 0.30f, c.g * 0.30f, c.b * 0.40f, alpha);
            for (int i = 0; i < 12; i++) GUI.Label(new Rect(r.x + DX[i] * o, r.y + DY[i] * o + o * 0.5f, r.width, r.height), s, st);
        }
        else
        {
            st.normal.textColor = new Color(0f, 0f, 0f, 0.30f * alpha);
            GUI.Label(new Rect(r.x, r.y + fs * 0.08f, r.width, r.height), s, st);
            GUI.Label(new Rect(r.x, r.y + fs * 0.04f, r.width, r.height), s, st);
        }
        st.normal.textColor = new Color(c.r, c.g, c.b, c.a * alpha);
        GUI.Label(r, s, st);
    }

    void OnGUI()
    {
        if (cam == null) return;
        var e = Event.current;
        float ppp = 1f;
        unit = cam.pixelHeight / (2f * cam.orthographicSize) / ppp;   // GUI points per world unit

        if (label == null)
        {
            label = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = uiFont != null ? FontStyle.Normal : FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
            if (uiFont != null) label.font = uiFont;
            labelI = new GUIStyle(label) { fontStyle = uiFont != null ? FontStyle.Italic : FontStyle.BoldAndItalic };
            logo = new GUIStyle(label) { fontStyle = logoFont != null ? FontStyle.Normal : FontStyle.Bold };
            if (logoFont != null) logo.font = logoFont;
        }

        if (e.isMouse && !transitioning) HandlePointer(e);
        if (e.type != EventType.Repaint) return;

        GUI.color = new Color(1f, 1f, 1f, 1f - fadeA);   // text fades together with the screen transition
        if (mode == Mode.Home) DrawHome();
        else
        {
            if (!settingsOpen && !gameOver) DrawHud();
            if (!settingsOpen) DrawPopups();
            if (settingsOpen) DrawSettingsText();
            if (gameOver && overRoot.activeSelf) DrawOverText();
        }
        DrawButtonLabels();
        GUI.color = Color.white;
    }

    void HandlePointer(Event e)
    {
        Vector3 w = EventToWorld(e.mousePosition);
        if (e.type == EventType.MouseDown)
        {
            pointer = w;
            pressedBtn = HitBtn(w);
            if (pressedBtn != null) Play(sPick, 0.5f);
            else if (settingsOpen)
            {
                // tap outside the settings panel closes it
                if (Mathf.Abs(w.x) > 3.9f || Mathf.Abs(w.y - 0.2f) > 4.3f) CloseSettings();
            }
            else if (CanPlayInput()) PickPiece(w);
        }
        else if (e.type == EventType.MouseDrag)
        {
            pointer = w;
        }
        else if (e.type == EventType.MouseUp)
        {
            pointer = w;
            if (pressedBtn != null)
            {
                var pb = pressedBtn;
                pressedBtn = null;
                if (HitBtn(w) == pb && pb.onClick != null) pb.onClick();
            }
            else if (CanPlayInput()) ReleasePiece();
            else drag = null;
        }
    }

    void DrawButtonLabels()
    {
        foreach (var b in btns)
        {
            if (b.text == null || !b.go.activeInHierarchy) continue;
            Txt(b.text, b.t.position + new Vector3(b.textDX, 0.02f, 0f), b.textSize * b.scale, Color.white, 1f, TextAnchor.MiddleCenter, 0f, true);
        }
    }

    void DrawLetters(string word, Vector3 center, float size, Color[] cols, float phase)
    {
        var st = logo != null ? logo : label;
        int fs = Mathf.RoundToInt(size * unit);
        st.fontSize = fs;
        st.alignment = TextAnchor.MiddleCenter;
        int n = word.Length;
        var cw = new float[n];
        float total = 0f;
        for (int i = 0; i < n; i++)
        {
            cw[i] = st.CalcSize(new GUIContent(word[i].ToString())).x;
            total += cw[i] * 0.93f;
        }
        Vector2 g = ToGui(center);
        float x = g.x - total / 2f;
        var old = GUI.matrix;
        for (int i = 0; i < n; i++)
        {
            float adv = cw[i] * 0.93f;
            float cx = x + adv / 2f;
            x += adv;
            float cy = g.y + Mathf.Sin(Time.time * 2.4f + phase + i * 0.9f) * fs * 0.045f;
            float tilt = Mathf.Sin(i * 2.1f + phase * 1.7f) * 5f + Mathf.Sin(Time.time * 1.3f + i) * 1.5f;
            GUI.matrix = old;
            GUIUtility.RotateAroundPivot(tilt, new Vector2(cx, cy));
            float rw = cw[i] + 8f;
            Color c = cols[i % cols.Length];
            string ch = word[i].ToString();
            st.normal.textColor = new Color(c.r * 0.45f, c.g * 0.45f, c.b * 0.60f, 1f);
            for (int k = 8; k >= 1; k--)   // solid 3D depth below the letter
                GUI.Label(new Rect(cx - rw / 2f, cy - fs + k * fs * 0.013f, rw, fs * 2f), ch, st);
            st.normal.textColor = c;
            GUI.Label(new Rect(cx - rw / 2f, cy - fs, rw, fs * 2f), ch, st);
            st.normal.textColor = new Color(1f, 1f, 1f, 0.22f);   // soft gloss on top
            GUI.Label(new Rect(cx - rw / 2f, cy - fs - fs * 0.02f, rw, fs * 2f), ch, st);
        }
        GUI.matrix = old;
    }

    void DrawHome()
    {
        if (diffOpen)
        {
            Txt("DIFFICULTIES", new Vector3(0f, 3.4f, 0f), 1.25f, Color.white, 1f, TextAnchor.MiddleCenter, 0.04f);
            Txt("Choose how hard the pieces are", new Vector3(0f, 2.3f, 0f), 0.5f, new Color(1f, 1f, 1f, 0.8f));
            return;
        }
        DrawLetters("BAMB", new Vector3(0f, 3.0f, 0f), 2.5f,
            new[] { new Color(1f, 0.62f, 0.12f), new Color(0.18f, 0.66f, 1f), new Color(0.98f, 0.25f, 0.30f), new Color(1f, 0.85f, 0.10f) }, 0f);
        DrawLetters("BOMB", new Vector3(0f, 0.75f, 0f), 2.1f,
            new[] { new Color(0.12f, 0.82f, 1f), new Color(0.12f, 0.82f, 1f), new Color(0.12f, 0.82f, 1f), new Color(0.12f, 0.82f, 1f) }, 1.3f);
        Txt("MADE BY YAMANKINAN GAMES", new Vector3(0f, -0.85f, 0f), 0.5f, new Color(0.42f, 0.74f, 1f), 1f, TextAnchor.MiddleCenter, 0f, true);
        if (best > 0)
            Txt("BEST  " + best, new Vector3(0f, -5.5f, 0f), 0.8f, new Color(1f, 0.85f, 0.3f));
    }

    void DrawHud()
    {
        Txt(best.ToString(), new Vector3(-3.5f, 7.4f, 0f), 0.9f, new Color(1f, 0.78f, 0.12f), 1f, TextAnchor.MiddleLeft);
        Txt(Mathf.RoundToInt(displayScoreF).ToString(), new Vector3(0f, 6.0f, 0f), 1.7f * (1f + 0.2f * scorePulse), Color.white);
        if (!tutorialSeen && !gameOver && !settingsOpen)
        {
            float a = 0.6f + 0.4f * Mathf.Sin(Time.time * 3f);
            Txt("Drag the blocks onto the board", new Vector3(0f, -4.5f, 0f), 0.5f, Color.white, a);
        }
    }

    void DrawPopups()
    {
        foreach (var p in popups)
        {
            float t = Time.time - p.t0;
            if (p.big)
            {
                float sc = t < 0.4f ? EaseOutBack(t / 0.4f) : 1f + 0.05f * Mathf.Sin((t - 0.4f) * 8f);
                float a = 1f - Mathf.Clamp01((t - 1.5f) / 0.5f);
                Color c = Color.HSVToRGB(Mathf.Repeat(t * 0.8f, 1f), 0.25f, 1f);
                Txt(p.text, p.world, p.size * sc, c, a, TextAnchor.MiddleCenter, 0.045f, true);
            }
            else
            {
                float a = 1f - Mathf.Clamp01((t - 0.7f) / 0.5f);
                float sc = t < 0.2f ? EaseOutBack(t / 0.2f) : 1f;
                Txt(p.text, p.world, p.size * sc, p.col, a, TextAnchor.MiddleCenter, 0.04f, true);
            }
        }
    }

    void DrawSettingsText()
    {
        Txt("Settings", new Vector3(0f, 3.85f, 0f), 0.9f, Color.white);
        Txt("Sound", new Vector3(-3.0f, 1.9f, 0f), 0.7f, Color.white, 1f, TextAnchor.MiddleLeft);
        Txt("Music", new Vector3(-3.0f, 0.4f, 0f), 0.7f, Color.white, 1f, TextAnchor.MiddleLeft);
        Txt("Home", new Vector3(-3.0f, -1.1f, 0f), 0.7f, Color.white, 1f, TextAnchor.MiddleLeft);
        Txt("Replay", new Vector3(-3.0f, -2.6f, 0f), 0.7f, Color.white, 1f, TextAnchor.MiddleLeft);
    }

    void DrawOverText()
    {
        float f = Mathf.Clamp01((Time.time - overStart - 0.6f) / 0.4f);
        Txt("GAME OVER", new Vector3(0f, 4.6f, 0f), 1.6f, Color.white, f, TextAnchor.MiddleCenter, 0.04f);
        Txt("No more space for your blocks", new Vector3(0f, 3.4f, 0f), 0.5f, new Color(1f, 1f, 1f, 0.75f), f);
        Txt("SCORE", new Vector3(0f, 2.3f, 0f), 0.5f, new Color(1f, 1f, 1f, 0.7f), f);
        Txt(score.ToString(), new Vector3(0f, 1.2f, 0f), 1.7f, Color.white, f);
        bool nb = score >= best && score > 0 && score > bestAtStart;
        Txt(nb ? "New Best!" : "BEST  " + best, new Vector3(0f, -0.3f, 0f), 0.8f, new Color(1f, 0.85f, 0.3f), f);
    }

    void OnApplicationPause(bool paused)
    {
        if (paused) PlayerPrefs.Save();
    }
}
