using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// motion3.json ファイルをパースして実行時にカーブを評価するクラス。
/// Live2D Cubism のモーションフォーマット（セグメントベース）を解釈する。
/// </summary>
public class Motion3Data
{
    public string Name;
    public float Duration;
    public bool Loop;
    public List<MotionCurve> Curves = new List<MotionCurve>();

    public class MotionCurve
    {
        public string ParameterId;
        public List<Segment> Segments = new List<Segment>();
    }

    public class Segment
    {
        public int Type; // 0=線形, 1=ベジェ, 2=ステップ, 3=逆ステップ
        public float StartTime, StartValue;
        public float EndTime, EndValue;
        // ベジェ制御点（type=1 のみ使用）
        public float Cx1Time, Cx1Value, Cx2Time, Cx2Value;
    }

    /// <summary>
    /// JSON 文字列から Motion3Data を生成する。
    /// </summary>
    public static Motion3Data Parse(string json, string name)
    {
        var raw = JsonUtility.FromJson<Motion3Json>(json);
        var data = new Motion3Data
        {
            Name = name,
            Duration = raw.Meta.Duration,
            Loop = raw.Meta.Loop
        };

        foreach (var curve in raw.Curves)
        {
            if (curve.Target != "Parameter") continue;

            var mc = new MotionCurve { ParameterId = curve.Id };
            var segs = curve.Segments;

            // 最初のキーポイント (time, value)
            float prevTime = segs[0];
            float prevValue = segs[1];
            int i = 2;

            while (i < segs.Length)
            {
                int type = (int)segs[i];
                i++;

                var seg = new Segment
                {
                    Type = type,
                    StartTime = prevTime,
                    StartValue = prevValue
                };

                switch (type)
                {
                    case 0: // 線形補間
                        seg.EndTime = segs[i];
                        seg.EndValue = segs[i + 1];
                        i += 2;
                        break;
                    case 1: // 3次ベジェ
                        seg.Cx1Time = segs[i];
                        seg.Cx1Value = segs[i + 1];
                        seg.Cx2Time = segs[i + 2];
                        seg.Cx2Value = segs[i + 3];
                        seg.EndTime = segs[i + 4];
                        seg.EndValue = segs[i + 5];
                        i += 6;
                        break;
                    case 2: // ステップ（前の値を保持）
                    case 3: // 逆ステップ（次の値に即時切替）
                        seg.EndTime = segs[i];
                        seg.EndValue = segs[i + 1];
                        i += 2;
                        break;
                }

                prevTime = seg.EndTime;
                prevValue = seg.EndValue;
                mc.Segments.Add(seg);
            }

            data.Curves.Add(mc);
        }

        return data;
    }

    /// <summary>
    /// 指定時刻での全パラメータ値を辞書に格納する。
    /// loopOverride でループ動作を上書きできる（null = motion3.json の設定に従う）。
    /// </summary>
    public void Evaluate(float time, Dictionary<string, float> output, bool? loopOverride = null)
    {
        bool shouldLoop = loopOverride ?? Loop;

        if (shouldLoop && Duration > 0f)
            time %= Duration;
        else if (!shouldLoop && Duration > 0f)
            time = Mathf.Min(time, Duration);

        foreach (var curve in Curves)
        {
            output[curve.ParameterId] = EvaluateCurve(curve, time);
        }
    }

    private static float EvaluateCurve(MotionCurve curve, float time)
    {
        if (curve.Segments.Count == 0) return 0f;

        var first = curve.Segments[0];
        if (time <= first.StartTime) return first.StartValue;

        foreach (var seg in curve.Segments)
        {
            if (time <= seg.EndTime)
                return EvaluateSegment(seg, time);
        }

        return curve.Segments[curve.Segments.Count - 1].EndValue;
    }

    private static float EvaluateSegment(Segment seg, float time)
    {
        switch (seg.Type)
        {
            case 0: // 線形補間
            {
                float range = seg.EndTime - seg.StartTime;
                if (range <= 0f) return seg.EndValue;
                float t = (time - seg.StartTime) / range;
                return Mathf.Lerp(seg.StartValue, seg.EndValue, t);
            }
            case 1: // 3次ベジェ（2Dパラメトリック）
            {
                // 二分探索でパラメータ u を求める（T(u) = time となる u）
                float lo = 0f, hi = 1f;
                for (int i = 0; i < 16; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    float tAtMid = CubicBezier(mid,
                        seg.StartTime, seg.Cx1Time, seg.Cx2Time, seg.EndTime);
                    if (tAtMid < time) lo = mid;
                    else hi = mid;
                }
                float u = (lo + hi) * 0.5f;
                return CubicBezier(u,
                    seg.StartValue, seg.Cx1Value, seg.Cx2Value, seg.EndValue);
            }
            case 2: // ステップ
                return seg.StartValue;
            case 3: // 逆ステップ
                return seg.EndValue;
            default:
                return seg.StartValue;
        }
    }

    /// <summary>
    /// 3次ベジェ曲線: B(t) = (1-t)³P₀ + 3(1-t)²tP₁ + 3(1-t)t²P₂ + t³P₃
    /// </summary>
    private static float CubicBezier(float t, float p0, float p1, float p2, float p3)
    {
        float u = 1f - t;
        return u * u * u * p0
             + 3f * u * u * t * p1
             + 3f * u * t * t * p2
             + t * t * t * p3;
    }

    // --- JSON デシリアライズ用ヘルパー ---

    [System.Serializable]
    private class Motion3Json
    {
        public Motion3Meta Meta;
        public Motion3Curve[] Curves;
    }

    [System.Serializable]
    private class Motion3Meta
    {
        public float Duration;
        public bool Loop;
    }

    [System.Serializable]
    private class Motion3Curve
    {
        public string Target;
        public string Id;
        public float[] Segments;
    }
}
