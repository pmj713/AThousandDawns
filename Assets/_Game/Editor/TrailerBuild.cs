using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace AThousandDawns.EditorTools
{
    // 트레일러 (12-03): TRAILER 정의를 켠 전용 빌드(Trailer/TrailerDirector가 들어가요)를 만들고, 그 빌드가 찍은 JPG 프레임 · 소리를 MP4로 묶어요.
    //   Unity.exe -batchmode -quit -projectPath . -executeMethod AThousandDawns.EditorTools.TrailerBuild.Build
    //   Builds/TrailerPlayer/AThousandDawns.exe -popupwindow -screen-width 1920 -screen-height 1080 -trailerOut Builds/Trailer -trailerMusic Assets/_Game/Audio/BGM
    //   Unity.exe -batchmode -quit -projectPath . -executeMethod AThousandDawns.EditorTools.TrailerBuild.Encode
    public static class TrailerBuild
    {
        const string PlayerPath = "Builds/TrailerPlayer/AThousandDawns.exe";
        const string OutDir = "Builds/Trailer";

        public static void Build()
        {
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = PlayerPath,
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = new[] { "TRAILER" },
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[트레일러 빌드] {report.summary.result} · 오류 {report.summary.totalErrors}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        public static void Encode()
        {
            var info = JsonUtility.FromJson<Info>(File.ReadAllText(Path.Combine(OutDir, "info.json")));
            var audioInfo = File.Exists(Path.Combine(OutDir, "audio.json")) ? JsonUtility.FromJson<AudioInfo>(File.ReadAllText(Path.Combine(OutDir, "audio.json"))) : null;
            var frames = Directory.GetFiles(Path.Combine(OutDir, "frames"), "*.jpg").OrderBy(f => f).ToArray();
            int width = info.width & ~1, height = info.height & ~1; // 짝수
            var video = new VideoTrackAttributes { frameRate = new MediaRational(info.fps), width = (uint)width, height = (uint)height, includeAlpha = false, bitRateMode = VideoBitrateMode.High };
            float[] audio = null;
            if (audioInfo != null)
            {
                var bytes = File.ReadAllBytes(Path.Combine(OutDir, "audio.f32"));
                audio = new float[bytes.Length / 4];
                System.Buffer.BlockCopy(bytes, 0, audio, 0, audio.Length * 4);
            }
            string path = Path.Combine(OutDir, "AThousandDawns_Trailer.mp4");
            var load = new Texture2D(2, 2);
            var frame = new Texture2D(width, height, TextureFormat.RGBA32, false);
            using (var encoder = audioInfo != null
                       ? new MediaEncoder(path, video, new AudioTrackAttributes { sampleRate = new MediaRational(audioInfo.rate), channelCount = (ushort)audioInfo.channels, language = "ko" })
                       : new MediaEncoder(path, video))
            {
                int per = audioInfo != null ? audioInfo.rate / info.fps * audioInfo.channels : 0;
                for (int i = 0; i < frames.Length; i++)
                {
                    load.LoadImage(File.ReadAllBytes(frames[i]));
                    frame.SetPixels32(load.width == width && load.height == height ? load.GetPixels32() : Crop(load, width, height));
                    frame.Apply();
                    encoder.AddFrame(frame);
                    if (audio != null)
                    {
                        using var samples = new NativeArray<float>(per, Allocator.Temp);
                        var buf = samples;
                        for (int s = 0; s < per; s++) { int idx = i * per + s; buf[s] = idx < audio.Length ? audio[idx] : 0f; }
                        encoder.AddSamples(buf);
                    }
                }
            }
            Object.DestroyImmediate(load);
            Object.DestroyImmediate(frame);
            Debug.Log($"[트레일러] {frames.Length}프레임 → {path}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static Color32[] Crop(Texture2D src, int width, int height)
        {
            var all = src.GetPixels32();
            var dst = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    dst[y * width + x] = all[y * src.width + x];
            return dst;
        }

        [System.Serializable] class Info { public int width, height, fps, frames; }
        [System.Serializable] class AudioInfo { public int rate, channels; }
    }
}
