using System;
using System.Collections;
using System.IO;
using System.Linq;
using AThousandDawns.Core;
using AThousandDawns.Enemies;
using AThousandDawns.Player;
using AThousandDawns.Prototype;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor.Media;
#endif

namespace AThousandDawns.Tests
{
    // 게임 트레일러 촬영 (12-03 빌드 준비): 실제 수묵 씬(Prototype_Run_Ink)에서 장면을 연출해 1920×1080 30fps MP4로 굳혀요.
    //   마을 → 죽림 → 폐사찰 → 장강 수채(철룡) → 천마총(천마) → 끝 제목. 화면은 HUD 없이 카메라만 (IMGUI는 안 찍혀요), 음악은 게임 BGM을 섞어요.
    //   결과: Builds/Trailer/AThousandDawns_Trailer.mp4 와 3초마다 정지 화면 PNG. 회귀 기록은 임시 파일을 써서 건드리지 않아요.
    //   직접 돌릴 때만 ([Explicit]): 평소 테스트 실행에는 끼지 않아요.
    [Explicit("트레일러 촬영 — 직접 돌릴 때만")]
    public class TrailerCapture : InputTestFixture
    {
        const int Width = 1920, Height = 1080, Fps = 30;
        const string Scene = "Prototype_Run_Ink";

        Keyboard _keyboard;
        Mouse _mouse;
        RenderTexture _rt;
        Texture2D _frame;
        int _frameIndex;
        string _outDir;
        float[] _titleMusic, _bossMusic;
        int _channels = 2, _rate = 44100;
        float _bossStart = -1f; // 보스 곡으로 넘어가는 영상 시각 (초)
        Text _title, _subtitle, _caption;
        Image _fade;
#if UNITY_EDITOR
        MediaEncoder _encoder;
#endif

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
        }

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator 트레일러_촬영()
        {
            _outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Trailer"));
            Directory.CreateDirectory(_outDir);
            string metaBackup = MetaSave.PathOverride;
            MetaSave.PathOverride = Path.Combine(_outDir, "trailer_meta.json");
            new MetaSave { runs = 1, tutorialFloorDone = true }.Save();
            float oldVolume = AudioListener.volume;
            AudioListener.volume = 0f; // 에디터 스피커로는 소리를 내지 않아요 (영상엔 따로 섞어요)

            yield return LoadMusic("Title.mp3", data => _titleMusic = data);
            yield return LoadMusic("Boss.mp3", data => _bossMusic = data);

            _rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            _frame = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
#if UNITY_EDITOR
            var video = new VideoTrackAttributes { frameRate = new MediaRational(Fps), width = Width, height = Height, includeAlpha = false, bitRateMode = UnityEditor.VideoBitrateMode.High };
            var audio = new AudioTrackAttributes { sampleRate = new MediaRational(_rate), channelCount = (ushort)_channels, language = "ko" };
            _encoder = new MediaEncoder(Path.Combine(_outDir, "AThousandDawns_Trailer.mp4"), video, audio);
#endif
            Time.captureFramerate = Fps;
            try
            {
                yield return VillageShot();
                yield return FightShot(0, "죽림", "대나무 숲의 녹림도", 6f, null);
                yield return FightShot(1, "폐사찰", "무너진 절의 파계승들", 5.5f, null);
                _bossStart = _frameIndex / (float)Fps;
                yield return FightShot(2, "장강 수채", "수채주 철룡", 6f, EnemyKind.IronDragon);
                yield return FightShot(3, "천마총", "천마", 6.5f, EnemyKind.HeavenlyDemon);
                yield return EndCard();
            }
            finally
            {
                Time.captureFramerate = 0;
                Time.timeScale = 1f;
                AudioListener.volume = oldVolume;
                MetaSave.PathOverride = metaBackup;
                RoomRun.SkipVillage = false;
                RoomRun.SeedOverride = 0;
#if UNITY_EDITOR
                _encoder?.Dispose();
#endif
                if (Camera.main != null) Camera.main.targetTexture = null;
                if (_rt != null) _rt.Release();
                Debug.Log($"[트레일러] {_frameIndex}프레임 ({_frameIndex / (float)Fps:0.0}초) → {_outDir}");
            }
        }

        // ── 장면

        IEnumerator VillageShot()
        {
            RoomRun.SkipVillage = false; // 회귀 1번 = 마을에서 시작
            yield return Load();
            var player = Object.FindAnyObjectByType<PlayerController>();
            yield return Settle(1f);
            Title("일조천회", "一朝千回 · A Thousand Dawns");
            yield return Record(7f, t =>
            {
                Fade(1f - Mathf.Clamp01(t / 1.2f));
                float a = t < 1.2f ? 0f : t < 2f ? (t - 1.2f) / 0.8f : t < 5.5f ? 1f : 1f - (t - 5.5f) / 1f;
                TitleAlpha(a);
                Hold(_keyboard.dKey, t > 0.5f && t < 3.5f); // 마을을 걸어요
                Hold(_keyboard.wKey, t > 2.5f && t < 6.5f);
                if (player != null) player.Heal(9999f);
            });
            Release(_keyboard.dKey);
            Release(_keyboard.wKey);
            TitleAlpha(0f);
            yield return FadeOut(0.4f);
        }

        IEnumerator FightShot(int region, string place, string line, float seconds, EnemyKind? boss)
        {
            RoomRun.SkipVillage = true;
            RoomRun.SeedOverride = 4200 + region * 7;
            yield return Load();
            var run = Object.FindAnyObjectByType<RoomRun>();
            var arena = Object.FindAnyObjectByType<PrototypeArena>();
            var director = Object.FindAnyObjectByType<EnemyDirector>();
            var player = Object.FindAnyObjectByType<PlayerController>();
            run.SetRegionForTest(region);
            run.BeginFork(2);
            run.ChooseFork(0);
            var room = run.Map.Rooms.FirstOrDefault(r => r.HasFight && r.FixedWaves == null && r.Kind == FloorRoomKind.Combat)
                       ?? run.Map.Rooms.FirstOrDefault(r => r.HasFight);
            if (room != null) run.Enter(room, 0);
            yield return Settle(1.2f);
            if (boss.HasValue && arena != null) arena.SpawnMaster(boss.Value);
            yield return Settle(0.6f);
            Caption(place, line);
            float dash = 0.8f, skill = 1.6f;
            bool ultimate = boss.HasValue;
            yield return Record(seconds, t =>
            {
                Fade(1f - Mathf.Clamp01(t / 0.4f));
                CaptionAlpha(t < 0.3f ? 0f : t < 0.8f ? (t - 0.3f) / 0.5f : t < seconds - 1.2f ? 1f : Mathf.Clamp01((seconds - 0.4f - t) / 0.8f));
                if (player == null) return;
                player.Heal(9999f);
                if (arena != null && arena.IsChoosing) arena.Choose(0);
                var target = Nearest(director, player.transform.position);
                if (target != null)
                {
                    var cam = Camera.main;
                    Vector3 sp = cam != null ? cam.WorldToScreenPoint(target.transform.position + Vector3.up * 0.8f) : new Vector3(Width * 0.5f, Height * 0.5f);
                    Set(_mouse.position, new Vector2(sp.x, sp.y));
                    Vector3 to = target.transform.position - player.transform.position; to.y = 0f;
                    Hold(_keyboard.wKey, to.z > 2.2f); Hold(_keyboard.sKey, to.z < -2.2f); // 붙어서 싸워요
                    Hold(_keyboard.dKey, to.x > 2.2f); Hold(_keyboard.aKey, to.x < -2.2f);
                    Hold(_mouse.leftButton, to.magnitude < 3.2f);
                }
                if (t > dash) { dash += 1.7f; Tap(_keyboard.spaceKey); }
                if (t > skill) { skill += 2.6f; Tap(_mouse.rightButton); }
                if (ultimate && t > seconds * 0.45f) { ultimate = false; player.FillGauge(); Tap(_keyboard.qKey); } // 절초 한 번
            });
            foreach (var k in new[] { _keyboard.wKey, _keyboard.aKey, _keyboard.sKey, _keyboard.dKey }) Release(k);
            Release(_mouse.leftButton);
            CaptionAlpha(0f);
            yield return FadeOut(0.35f);
        }

        IEnumerator EndCard()
        {
            Title("일조천회", "죽어도 다시, 천 번의 새벽");
            Fade(1f);
            yield return Record(4.5f, t =>
            {
                Fade(1f);
                TitleAlpha(t < 0.6f ? t / 0.6f : t < 3.6f ? 1f : 1f - (t - 3.6f) / 0.9f);
            });
        }

        // ── 촬영 도구

        IEnumerator Load()
        {
            Debug.Log($"[트레일러] 장면 불러오기 · 지금 {_frameIndex}프레임");
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            yield return null;
            BuildOverlay();
            var cam = Camera.main;
            if (cam != null) cam.targetTexture = _rt; // HUD(IMGUI) 없이 카메라만
        }

        // 찍지 않고 흘려보내요 (적이 나오고 카메라가 자리 잡을 때까지)
        IEnumerator Settle(float seconds)
        {
            int n = Mathf.RoundToInt(seconds * Fps);
            for (int i = 0; i < n; i++)
            {
                var player = Object.FindAnyObjectByType<PlayerController>();
                if (player != null) player.Heal(9999f);
                yield return null;
            }
        }

        IEnumerator Record(float seconds, Action<float> tick)
        {
            int n = Mathf.RoundToInt(seconds * Fps);
            for (int i = 0; i < n; i++)
            {
                tick(i / (float)Fps);
                yield return null; // 배치 모드에선 WaitForEndOfFrame이 안 와요: 카메라를 직접 그려요 (Capture)
                Capture();
            }
        }

        IEnumerator FadeOut(float seconds)
        {
            yield return Record(seconds, t => Fade(Mathf.Clamp01(t / seconds)));
        }

        void Capture()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                if (cam.targetTexture != _rt) cam.targetTexture = _rt;
                cam.Render();
            }
            var prev = RenderTexture.active;
            RenderTexture.active = _rt;
            _frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            _frame.Apply();
            RenderTexture.active = prev;
#if UNITY_EDITOR
            _encoder.AddFrame(_frame);
            AddAudio();
#endif
            if (_frameIndex % (Fps * 3) == Fps) File.WriteAllBytes(Path.Combine(_outDir, $"still_{_frameIndex / Fps:00}s.png"), _frame.EncodeToPNG());
            _frameIndex++;
        }

#if UNITY_EDITOR
        // 영상 한 프레임만큼 음악: 타이틀 곡으로 시작해 보스 장면부터 보스 곡으로 1초 동안 넘어가요. 끝 2초는 줄여요
        void AddAudio()
        {
            int per = _rate / Fps;
            using var samples = new NativeArray<float>(per * _channels, Allocator.Temp);
            var buf = samples;
            float total = _frameIndex / (float)Fps;
            for (int i = 0; i < per; i++)
            {
                float time = total + i / (float)_rate;
                float boss = _bossStart < 0f ? 0f : Mathf.Clamp01(time - _bossStart);
                float master = Mathf.Clamp01(time / 0.8f);
                for (int c = 0; c < _channels; c++)
                {
                    float a = Sample(_titleMusic, time, c), b = _bossStart < 0f ? 0f : Sample(_bossMusic, time - _bossStart + 2f, c); // 보스 곡은 2초 들어간 데부터
                    buf[i * _channels + c] = (a * (1f - boss) + b * boss) * master * 0.9f;
                }
            }
            _encoder.AddSamples(buf);
        }
#endif

        float Sample(float[] data, float time, int channel)
        {
            if (data == null || time < 0f) return 0f;
            int idx = Mathf.FloorToInt(time * _rate) * _channels + channel;
            return idx >= 0 && idx < data.Length ? data[idx] : 0f;
        }

        IEnumerator LoadMusic(string file, Action<float[]> done)
        {
            string path = Path.Combine(Application.dataPath, "_Game/Audio/BGM", file);
            using var req = UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace('\\', '/'), AudioType.MPEG);
            ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = false;
            yield return req.SendWebRequest();
            var clip = DownloadHandlerAudioClip.GetContent(req);
            if (clip == null) { Debug.LogWarning($"[트레일러] 음악을 못 읽었어요: {file}"); yield break; }
            while (clip.loadState == AudioDataLoadState.Loading) yield return null;
            _rate = clip.frequency;
            _channels = clip.channels;
            var data = new float[Mathf.Min(clip.samples, clip.frequency * 60) * clip.channels]; // 1분이면 충분해요
            clip.GetData(data, 0);
            done(data);
        }

        void Hold(UnityEngine.InputSystem.Controls.ButtonControl key, bool down)
        {
            if (down && !key.isPressed) Press(key);
            else if (!down && key.isPressed) Release(key);
        }

        void Tap(UnityEngine.InputSystem.Controls.ButtonControl key)
        {
            Press(key);
            Release(key);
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

        // ── 글자 · 암전 (카메라에 붙은 화면 캔버스라 영상에 같이 찍혀요)

        void BuildOverlay()
        {
            var cam = Camera.main;
            var go = new GameObject("Trailer Overlay");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = cam != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = cam;
            canvas.planeDistance = cam != null ? cam.nearClipPlane + 0.05f : 1f;
            canvas.sortingOrder = 999;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(Width, Height);
            var font = Resources.Load<Font>("Fonts/GowunBatang-Bold");
            _fade = NewImage(go.transform, Color.black);
            _title = NewText(go.transform, font, 150, new Vector2(0f, 60f));
            _subtitle = NewText(go.transform, font, 46, new Vector2(0f, -70f));
            _caption = NewText(go.transform, font, 64, new Vector2(-380f, -360f), TextAnchor.LowerLeft);
            ((RectTransform)_caption.transform).sizeDelta = new Vector2(1100f, 200f); // 왼쪽 아래 두 줄 (곳 이름 · 한 줄 소개)
            TitleAlpha(0f);
            CaptionAlpha(0f);
            Fade(1f);
        }

        static Image NewImage(Transform parent, Color color)
        {
            var go = new GameObject("Fade", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        static Text NewText(Transform parent, Font font, int size, Vector2 pos, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(1600f, size * 1.6f);
            rt.anchoredPosition = pos;
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.color = new Color(0.97f, 0.93f, 0.84f);
            text.raycastTarget = false;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(3f, -3f);
            return text;
        }

        void Title(string title, string sub)
        {
            if (_title != null) _title.text = title;
            if (_subtitle != null) _subtitle.text = sub;
        }

        void TitleAlpha(float a)
        {
            SetAlpha(_title, a);
            SetAlpha(_subtitle, a * 0.9f);
        }

        void Caption(string place, string line)
        {
            if (_caption != null) _caption.text = $"{place}\n<size=36>{line}</size>";
        }

        void CaptionAlpha(float a) => SetAlpha(_caption, a);

        void Fade(float a)
        {
            if (_fade != null) _fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(a));
        }

        static void SetAlpha(Graphic g, float a)
        {
            if (g == null) return;
            var c = g.color;
            c.a = Mathf.Clamp01(a);
            g.color = c;
        }
    }
}
