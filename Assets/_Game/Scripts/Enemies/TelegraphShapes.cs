using System.Collections.Generic;
using UnityEngine;

namespace AThousandDawns.Enemies
{
    // 바닥 예고 모양. x = 오른쪽, y = 앞. 모두 볼록 다각형이고 위에서 봤을 때 시계 방향이에요.
    public static class TelegraphShapes
    {
        // 전진 베기: 부채꼴(반경 radius, 각도 angle)을 앞으로 lunge만큼 밀면서 쓸고 지나간 자리.
        // 시작점의 쐐기 + 옆 폭이 radius·sin(angle/2)인 띠 + 끝의 호.
        public static List<Vector2> Lunge(float radius, float angleDeg, float lunge, int arcSegments = 12)
        {
            float half = angleDeg * 0.5f * Mathf.Deg2Rad;
            float side = radius * Mathf.Sin(half);
            float front = radius * Mathf.Cos(half);

            var points = new List<Vector2> { Vector2.zero };
            if (lunge > 1e-4f) points.Add(new Vector2(-side, front));
            for (int i = 0; i <= arcSegments; i++)
            {
                float a = Mathf.Lerp(-half, half, i / (float)arcSegments);
                points.Add(new Vector2(Mathf.Sin(a) * radius, lunge + Mathf.Cos(a) * radius));
            }
            if (lunge > 1e-4f) points.Add(new Vector2(side, front));
            return points;
        }

        // 폭발·소환: 가운데가 원점인 원.
        public static List<Vector2> Circle(float radius, int segments = 28)
        {
            var points = new List<Vector2>(segments);
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                points.Add(new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * radius);
            }
            return points;
        }

        // 돌진·화살: 폭 width, 길이 length인 직사각형 (시작점이 뒤쪽 가운데).
        public static List<Vector2> Rect(float width, float length)
        {
            float w = width * 0.5f;
            return new List<Vector2> { new Vector2(-w, 0f), new Vector2(-w, length), new Vector2(w, length), new Vector2(w, 0f) };
        }

        // 별: 가운데에서 rays갈래로 뻗은 폭 width, 길이 length 직선 (첫 갈래가 앞, 오우거 몽둥이 내려찍기). 가운데 기준 별 모양이라 부채꼴로 채워져요
        public static List<Vector2> Star(int rays, float width, float length)
        {
            var points = new List<Vector2>(rays * 3);
            float half = Mathf.PI / rays, w = width * 0.5f, inner = w / Mathf.Sin(half);
            for (int i = 0; i < rays; i++)
            {
                float a = i * 2f * half;
                var d = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                var s = new Vector2(d.y, -d.x);
                points.Add(d * length - s * w);
                points.Add(d * length + s * w);
                points.Add(new Vector2(Mathf.Sin(a + half), Mathf.Cos(a + half)) * inner); // 이웃 갈래와 만나는 안쪽 모서리
            }
            return points;
        }
    }
}
