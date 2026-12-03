#if TRAILER
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AThousandDawns.Core;
using AThousandDawns.Enemies;
using AThousandDawns.Player;
using AThousandDawns.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace AThousandDawns.Trailer
{
    // 트레일러 촬영 연출 (TRAILER 정의를 켠 트레일러 전용 빌드에만 들어가요, EditorTools/TrailerBuild).
    //   실제 화면(IMGUI 회귀록 포함)을 30fps로 JPG 프레임에 담고, 게임 BGM을 섞은 소리를 raw float로 남겨요 → TrailerBuild.Encode가 MP4로 묶어요.
    //   장면: 마을(매화나무에 가서 회귀록을 펼쳐요) → 죽림 → 폐사찰 → 장강 수채(철룡) → 천마총(천마) → 끝 제목.
    //   입력은 가짜 키보드 · 마우스 상태로 넣어요 (촬영하는 동안 마우스 · 키보드를 만지면 섞여요). 회귀 기록은 임시 파일을 써요.
    //   실행: AThousandDawns.exe -popupwindow -screen-width 1920 -screen-height 1080 -trailerOut <폴더> -trailerMusic <BGM 폴더>
    public sealed class TrailerDirector : MonoBehaviour
    {
        const int Fps = 30;
        const string Scene = "Prototype_Run_Ink";

        string _out, _music;
        int _frame;
        bool _cut; // Record를 이 프레임에서 끝내요
        int _bossFrame = -1, _logoFrame = -1; // 보스 곡으로 넘어가는 · 로고가 시작하는 프레임
        readonly HashSet<Key> _held = new HashSet<Key>(), _tap = new HashSet<Key>();
        bool _left, _rightTap;
        Vector2 _mouse;
        float _fade = 1f, _titleAlpha, _captionAlpha;
        string _title = "", _subtitle = "", _caption = "", _captionLine = "";
        GUIStyle _titleStyle, _subStyle, _capStyle, _capLineStyle;
        Font _font;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<TrailerDirector>() != null) return;
            var go = new GameObject("Trailer Director");
            DontDestroyOnLoad(go);
            go.AddComponent<TrailerDirector>();
        }

        void Start()
        {
            _out = Arg("-trailerOut") ?? Path.Combine(Application.persistentDataPath, "Trailer");
            _music = Arg("-trailerMusic");
            Directory.CreateDirectory(Path.Combine(_out, "frames"));
            var audioOnly = Arg("-trailerAudioOnly"); // "프레임,보스 곡 프레임,로고 프레임": 찍지 않고 소리만 다시 섞어요 (찍어 둔 프레임은 그대로)
            if (audioOnly == null) foreach (var f in Directory.GetFiles(Path.Combine(_out, "frames"), "*.jpg")) File.Delete(f);
            MetaSave.PathOverride = Path.Combine(_out, "trailer_meta.json");
            new MetaSave { runs = 1, tutorialFloorDone = true }.Save();
            AudioListener.volume = 0f; // 촬영 중 스피커로는 소리를 내지 않아요 (소리는 따로 섞어요)
            _font = Resources.Load<Font>("Fonts/GowunBatang-Bold");
            Application.logMessageReceived += (msg, stack, type) => { if (type == LogType.Exception) { Debug.Log("[트레일러] 예외로 멈춰요"); Application.Quit(1); } }; // 멈춘 채 남지 않게
            if (audioOnly != null) StartCoroutine(AudioOnly(audioOnly));
            else StartCoroutine(Run());
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        // 보스 곡이 나오는 동안 미니보스(고수) · 보스를 3초씩 빠르게 이어 붙여요 (플레이테스트 12-03). 지역 · 이름 · 자막 소개
        static readonly (int region, EnemyKind kind, string name, string line)[] Bosses =
        {
            (0, EnemyKind.Nokrim, "녹림왕", "죽림의 주인"),
            (0, EnemyKind.Qingzhu, "청죽객", "죽림 고수"),
            (1, EnemyKind.Hyegwang, "파계승 혜광", "폐사찰 고수"),
            (1, EnemyKind.BloodBuddha, "혈불", "폐사찰의 주인"),
            (2, EnemyKind.IronDragon, "수채주 철룡", "장강 수채의 주인"),
            (1, EnemyKind.Ogre, "오우거", "차원 너머에서"),
            (2, EnemyKind.DeathKnight, "데스나이트", "차원 너머에서"),
        };

        IEnumerator Run()
        {
            Time.captureFramerate = Fps;
            yield return VillageShot();
            yield return FightShot(0, "죽림", "대나무 숲의 녹림도", 5f, null);
            yield return FightShot(1, "폐사찰", "무너진 절의 파계승들", 4.5f, null);
            _bossFrame = _frame; // 여기서부터 보스 곡
            foreach (var b in Bosses) yield return FightShot(b.region, b.name, b.line, 3f, b.kind, fade: 0.18f);
            yield return FightShot(3, "천마", "천마총의 끝", 8f, EnemyKind.HeavenlyDemon, ultimate: true, fade: 0.18f, flashOut: true); // 마지막 보스전은 길게, 흰 번쩍임으로 끊어요
            _logoFrame = _frame;
            yield return LogoCard();
            Time.captureFramerate = 0;
            yield return WriteAudio();
            File.WriteAllText(Path.Combine(_out, "info.json"), $"{{\"width\":{Screen.width},\"height\":{Screen.height},\"fps\":{Fps},\"frames\":{_frame}}}");
            Debug.Log($"[트레일러] {_frame}프레임 ({_frame / (float)Fps:0.0}초) → {_out}");
            Application.Quit();
        }

        // 소리만 다시 섞기: 찍어 둔 영상의 프레임 수 · 보스 곡 시작 · 로고 시작 프레임을 받아 audio.f32만 새로 써요
        IEnumerator AudioOnly(string spec)
        {
            var parts = spec.Split(',');
            _frame = int.Parse(parts[0]);
            _bossFrame = parts.Length > 1 ? int.Parse(parts[1]) : -1;
            _logoFrame = parts.Length > 2 ? int.Parse(parts[2]) : -1;
            yield return WriteAudio();
            Debug.Log($"[트레일러] 소리만 다시 섞었어요 · {_frame}프레임 ({_frame / (float)Fps:0.0}초)");
            Application.Quit();
        }

        // ── 장면

        // 마을: 제목이 뜨는 동안 객잔 마루에서 마을 어귀로 걸어 나가요. 어귀를 나서면 게임의 먹 전환(떠나기)이 화면을 덮고, 덮이면 죽림으로 끊어요 (12-03)
        IEnumerator VillageShot()
        {
            RoomRun.SkipVillage = false; // 회귀 1번 = 마을에서 시작
            RoomRun.Transitions = true;  // 어귀를 나서는 먹 전환을 보여 줘요
            yield return Load();
            var run = FindAnyObjectByType<RoomRun>();
            var player = FindAnyObjectByType<PlayerController>();
            SetHud(false);
            yield return Settle(0.8f);
            _title = "일조천회";
            _subtitle = "一朝千回 · A Thousand Dawns";
            float departed = -1f;
            yield return Record(9f, t =>
            {
                _fade = 1f - Mathf.Clamp01(t / 1f);
                _titleAlpha = t < 0.8f ? 0f : Mathf.Clamp01((t - 0.8f) / 0.7f); // 떠서 죽림으로 넘어갈 때까지 남아요 (FightShot 첫 1초에 사라져요)
                if (departed < 0f && AThousandDawns.Fx.InkTransition.IsPlaying) departed = t;
                if (departed >= 0f) { Walk(Vector3.zero); _fade = Mathf.Clamp01((t - departed - 0.85f) / 0.3f); if (t - departed >= 1.15f) _cut = true; return; } // 수묵화가 다 펼쳐지면(약 0.9초) 검게 닫고 끊어요 (그 뒤 갈림길 두루마리가 나와요)
                if (player == null || run == null) return;
                player.Heal(9999f);
                Vector3 to = run.VillageExit - player.transform.position; to.y = 0f;
                Walk(to); // 어귀까지 걸어요 (닿으면 RoomRun이 떠나요)
            });
            Walk(Vector3.zero);
            RoomRun.Transitions = false;
        }

        // boss가 없으면 그 지역 싸우는 방 하나 (일반 적 웨이브), 있으면 층 첫 방에 그 보스만 불러 일대일
        IEnumerator FightShot(int region, string place, string line, float seconds, EnemyKind? boss, bool ultimate = false, float fade = 0.4f, bool flashOut = false)
        {
            RoomRun.SkipVillage = true;
            RoomRun.SeedOverride = 4200 + region * 7;
            RoomRun.Transitions = false; // 갈림길 · 층 먹 전환 없이 바로 (전환이 끝나야 지도가 생겨요)
            yield return Load();
            var run = FindAnyObjectByType<RoomRun>();
            var arena = FindAnyObjectByType<PrototypeArena>();
            var director = FindAnyObjectByType<EnemyDirector>();
            var player = FindAnyObjectByType<PlayerController>();
            SetHud(false); // 전투는 화면만
            run.SetRegionForTest(region);
            run.BeginFork(2);
            run.ChooseFork(0);
            if (!boss.HasValue)
            {
                var room = run.Map.Rooms.FirstOrDefault(r => r.HasFight && r.FixedWaves == null && r.Kind == FloorRoomKind.Combat)
                           ?? run.Map.Rooms.FirstOrDefault(r => r.HasFight);
                if (room != null) run.Enter(room, 0);
                yield return Settle(1.8f);
            }
            else
            {
                yield return Settle(0.3f);
                if (arena != null) arena.SpawnMaster(boss.Value);
                yield return Settle(1.1f); // 깨어나 다가와요
            }
            Debug.Log($"[트레일러] {place}: 적 {director.Enemies.Count}");
            _caption = place;
            _captionLine = line;
            float dash = 0.8f, skill = 1.2f;
            float titleFrom = _titleAlpha; // 마을에서 뜬 제목은 죽림이 밝아지는 동안 사라져요 (12-03)
            yield return Record(seconds, t =>
            {
                _fade = 1f - Mathf.Clamp01(t / fade);
                if (titleFrom > 0f) _titleAlpha = titleFrom * Mathf.Clamp01(1f - t / 1f);
                float c = titleFrom > 0f ? t - 0.8f : t; // 제목이 사라진 뒤에 지역 자막
                _captionAlpha = c < 0.15f ? 0f : c < 0.5f ? (c - 0.15f) / 0.35f : t < seconds - 0.6f ? 1f : Mathf.Clamp01((seconds - 0.2f - t) / 0.4f);
                if (player == null) return;
                player.Heal(9999f);
                if (arena != null && arena.IsChoosing) arena.Choose(0);
                var target = Nearest(director, player.transform.position);
                if (target != null)
                {
                    var cam = Camera.main;
                    if (cam != null) { var sp = cam.WorldToScreenPoint(target.transform.position + Vector3.up * 0.8f); _mouse = new Vector2(sp.x, sp.y); }
                    Vector3 to = target.transform.position - player.transform.position; to.y = 0f;
                    Walk(to.magnitude > 2.4f ? to : Vector3.zero); // 붙어서 싸워요
                    _left = to.magnitude < 3.4f;
                }
                else { Walk(Vector3.zero); _left = false; }
                if (t > dash) { dash += 1.6f; _tap.Add(Key.Space); }
                if (t > skill) { skill += 2.2f; _rightTap = true; }
                if (ultimate && t > seconds * (flashOut ? 0.62f : 0.4f)) { ultimate = false; player.FillGauge(); _tap.Add(Key.Q); } // 절초 한 번 (마지막 보스전은 끝 무렵에)
                if (flashOut) _flash = Mathf.Clamp01((t - (seconds - 0.35f)) / 0.35f); // 끝 0.35초 하얗게 번쩍
            });
            Walk(Vector3.zero);
            _left = false;
            _captionAlpha = 0f;
            if (!flashOut) yield return FadeOut(Mathf.Max(0.2f, fade));
        }

        // 끝: 흰 번쩍임에서 한지 바탕으로 가라앉으며 붓글씨 로고(一朝千回)가 떠오르고, 붉은 낙관이 쾅 찍혀요. 그 아래 이름 · 영문, 끝은 검게
        IEnumerator LogoCard()
        {
            _logo = Resources.Load<Texture2D>("TitleArt/Title");
            _seal = Resources.Load<Texture2D>("TitleArt/Seal");
            _fade = 0f;
            _title = "";
            _subtitle = "일조천회 · A Thousand Dawns";
            yield return Record(5.5f, t =>
            {
                _flash = Mathf.Clamp01(1f - t / 0.5f);                 // 흰 빛이 걷혀요
                _paper = 1f;
                _logoAlpha = Mathf.Clamp01((t - 0.25f) / 0.8f);
                _logoScale = 1.06f - 0.06f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.25f) / 1.4f));
                float stamp = t - 1.45f;                                 // 낙관
                _sealAlpha = stamp < 0f ? 0f : 1f;
                _sealScale = stamp < 0f ? 1.8f : Mathf.Lerp(1.8f, 1f, Mathf.Clamp01(stamp / 0.12f));
                _titleAlpha = Mathf.Clamp01((t - 1.9f) / 0.6f);
                _fade = Mathf.Clamp01((t - 4.6f) / 0.9f);               // 검게 닫혀요
            });
        }

        Texture2D _logo, _seal;
        float _flash, _paper, _logoAlpha, _logoScale = 1f, _sealAlpha, _sealScale = 1f;
        static readonly Color Paper = new Color(0.94f, 0.91f, 0.84f), Ink = new Color(0.12f, 0.1f, 0.09f);

        // ── 촬영 도구

        IEnumerator Load()
        {
            Debug.Log($"[트레일러] 장면 불러오기 · 지금 {_frame}프레임");
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            // 빌드에선 씬 준비(Start)가 한두 프레임 늦어요: 판 · 플레이어가 생길 때까지 기다려요
            for (int i = 0; i < 120 && (FindAnyObjectByType<RoomRun>() == null || FindAnyObjectByType<PlayerController>() == null); i++) yield return null;
            for (int i = 0; i < 3; i++) yield return null;
        }

        IEnumerator Settle(float seconds)
        {
            for (int i = 0, n = Mathf.RoundToInt(seconds * Fps); i < n; i++)
            {
                var player = FindAnyObjectByType<PlayerController>();
                if (player != null) player.Heal(9999f);
                yield return null;
            }
        }

        IEnumerator Record(float seconds, Action<float> tick)
        {
            for (int i = 0, n = Mathf.RoundToInt(seconds * Fps); i < n; i++)
            {
                tick(i / (float)Fps);
                yield return new WaitForEndOfFrame(); // 다 그려진 화면 (LateUpdate · IMGUI 뒤)
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_out, "frames", $"f{_frame:00000}.jpg"), tex.EncodeToJPG(92));
                Destroy(tex);
                _frame++;
                if (_cut) { _cut = false; yield break; } // 장면을 여기서 끊어요
            }
        }

        IEnumerator FadeOut(float seconds)
        {
            yield return Record(seconds, t => _fade = Mathf.Clamp01(t / seconds));
        }

        static void SetHud(bool on)
        {
            var hud = FindAnyObjectByType<PrototypeHud>();
            if (hud != null) hud.enabled = on;
        }

        // 이동: 화면 위 = +z (W), 오른쪽 = +x (D)
        void Walk(Vector3 dir)
        {
            foreach (var k in new[] { Key.W, Key.A, Key.S, Key.D }) _held.Remove(k);
            if (dir.sqrMagnitude < 0.04f) return;
            dir.Normalize();
            if (dir.z > 0.38f) _held.Add(Key.W);
            if (dir.z < -0.38f) _held.Add(Key.S);
            if (dir.x > 0.38f) _held.Add(Key.D);
            if (dir.x < -0.38f) _held.Add(Key.A);
        }

        // 매 프레임 가짜 입력 상태를 넣어요 (누른 채 · 한 번 누르기는 다음 프레임에 떼요)
        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard != null) InputSystem.QueueStateEvent(keyboard, new KeyboardState(_held.Concat(_tap).ToArray()));
            if (mouse != null) InputSystem.QueueStateEvent(mouse, new MouseState { position = _mouse }.WithButton(MouseButton.Left, _left).WithButton(MouseButton.Right, _rightTap));
            _tap.Clear();
            _rightTap = false;
        }

        static EnemyBrain Nearest(EnemyDirector director, Vector3 from)
        {
            if (director == null) return null;
            EnemyBrain best = null;
            float d = float.MaxValue;
            foreach (var e in director.Enemies)
            {
                if (e == null || e.IsDead || e.Damageable == null || !e.Damageable.Targetable) continue;
                float s = (e.transform.position - from).sqrMagnitude;
                if (s < d) { d = s; best = e; }
            }
            return best;
        }

        // ── 제목 · 자막 · 암전 (IMGUI라 화면 캡처에 같이 찍혀요)

        void OnGUI()
        {
            GUI.depth = -1000;
            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle { font = _font, fontSize = 150, alignment = TextAnchor.MiddleCenter };
                _subStyle = new GUIStyle(_titleStyle) { fontSize = 46 };
                _capStyle = new GUIStyle(_titleStyle) { fontSize = 64, alignment = TextAnchor.LowerLeft };
                _capLineStyle = new GUIStyle(_capStyle) { fontSize = 36, alignment = TextAnchor.UpperLeft };
            }
            float s = Screen.height / 1080f;
            var m = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s;
            if (_paper > 0f) // 로고 카드: 한지 바탕 · 붓글씨 로고 · 낙관 · 이름
            {
                GUI.color = new Color(Paper.r, Paper.g, Paper.b, _paper);
                GUI.DrawTexture(new Rect(0f, 0f, w, 1080f), Texture2D.whiteTexture);
                if (_logo != null && _logoAlpha > 0f)
                {
                    float h = 760f * _logoScale, lw = h * _logo.width / (float)_logo.height;
                    var r = new Rect(w * 0.5f - lw * 0.5f, 470f - h * 0.5f, lw, h);
                    GUI.color = new Color(1f, 1f, 1f, _logoAlpha);
                    GUI.DrawTexture(r, _logo);
                    if (_seal != null && _sealAlpha > 0f)
                    {
                        float ss = 120f * _sealScale;
                        GUI.color = new Color(1f, 1f, 1f, _sealAlpha);
                        GUI.DrawTexture(new Rect(r.xMax + 18f - ss * 0.5f + 60f, 470f + 380f - 150f - ss * 0.5f, ss, ss), _seal); // 로고 오른쪽 아래
                    }
                }
                if (_titleAlpha > 0f && !string.IsNullOrEmpty(_subtitle))
                {
                    _subStyle.normal.textColor = new Color(Ink.r, Ink.g, Ink.b, _titleAlpha);
                    GUI.Label(new Rect(0f, 900f, w, 80f), _subtitle, _subStyle);
                }
            }
            if (_flash > 0f)
            {
                GUI.color = new Color(1f, 0.98f, 0.94f, _flash);
                GUI.DrawTexture(new Rect(0f, 0f, w, 1080f), Texture2D.whiteTexture);
            }
            if (_fade > 0f)
            {
                GUI.color = new Color(0f, 0f, 0f, _fade);
                GUI.DrawTexture(new Rect(0f, 0f, w, 1080f), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            if (_paper <= 0f)
            {
                Label(new Rect(0f, 440f, w, 200f), _title, _titleStyle, _titleAlpha);
                Label(new Rect(0f, 600f, w, 80f), _subtitle, _subStyle, _titleAlpha * 0.9f);
            }
            Label(new Rect(40f, 760f, 1100f, 100f), _caption, _capStyle, _captionAlpha);
            Label(new Rect(42f, 870f, 1100f, 60f), _captionLine, _capLineStyle, _captionAlpha);
            GUI.color = Color.white;
            GUI.matrix = m;
        }

        static void Label(Rect r, string text, GUIStyle style, float alpha)
        {
            if (alpha <= 0.001f || string.IsNullOrEmpty(text)) return;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.85f * alpha);
            GUI.Label(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), text, style); // 그림자
            style.normal.textColor = new Color(0.97f, 0.93f, 0.84f, alpha);
            GUI.Label(r, text, style);
        }

        // ── 소리: 타이틀 곡으로 시작해 보스 장면부터 보스 곡으로 1초 동안 넘어가요. 끝 1.5초는 줄여요

        IEnumerator WriteAudio()
        {
            float[] title = null, bossSong = null;
            int rate = 44100, channels = 2;
            if (!string.IsNullOrEmpty(_music))
            {
                yield return LoadMusic(Path.Combine(_music, "Title.mp3"), (d, r, c) => { title = d; rate = r; channels = c; });
                yield return LoadMusic(Path.Combine(_music, "Boss.mp3"), (d, r, c) => bossSong = d);
            }
            float length = _frame / (float)Fps, bossAt = _bossFrame < 0 ? -1f : _bossFrame / (float)Fps, logoAt = _logoFrame < 0 ? length - 1.5f : _logoFrame / (float)Fps;
            int total = Mathf.RoundToInt(length * rate);
            using var writer = new BinaryWriter(File.Create(Path.Combine(_out, "audio.f32")));
            for (int i = 0; i < total; i++)
            {
                float time = i / (float)rate;
                float toBoss = bossAt < 0f ? 0f : Mathf.Clamp01(time - bossAt);
                float master = Mathf.Clamp01(time / 0.8f) * Mathf.Clamp01(1f - (time - logoAt) / 4.1f) * 0.9f; // 로고가 뜨면서 줄어들어 4.1초 뒤 사라져요 (12-03: 49.6초 → 53.7초)
                for (int c = 0; c < channels; c++)
                {
                    float a = Sample(title, time, c, rate, channels), b = bossAt < 0f ? 0f : Sample(bossSong, time - bossAt + 2f, c, rate, channels); // 보스 곡은 2초 들어간 데부터
                    writer.Write((a * (1f - toBoss) + b * toBoss) * master);
                }
            }
            File.WriteAllText(Path.Combine(_out, "audio.json"), $"{{\"rate\":{rate},\"channels\":{channels}}}");
        }

        static float Sample(float[] data, float time, int channel, int rate, int channels)
        {
            if (data == null || time < 0f) return 0f;
            int idx = Mathf.FloorToInt(time * rate) * channels + channel;
            return idx >= 0 && idx < data.Length ? data[idx] : 0f;
        }

        static IEnumerator LoadMusic(string path, Action<float[], int, int> done)
        {
            using var req = UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace('\\', '/'), AudioType.MPEG);
            ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
            yield return req.SendWebRequest();
            var clip = req.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(req) : null;
            if (clip == null) { Debug.LogWarning($"[트레일러] 음악을 못 읽었어요: {path}"); yield break; }
            while (clip.loadState == AudioDataLoadState.Loading) yield return null;
            var data = new float[Mathf.Min(clip.samples, clip.frequency * 60) * clip.channels];
            clip.GetData(data, 0);
            done(data, clip.frequency, clip.channels);
        }
    }
}
#endif
