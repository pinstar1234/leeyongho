using UnityEngine;
using InfraTown.Population;

namespace InfraTown.Power
{
    /// <summary>
    /// 전력·가스 월 구매량 최대치 계산 (사용자 기획 2026-12-16): 지원금 최대치처럼 인구에 비례해 늘어난다.
    /// 최대치 = 기본값 + 인구 × 1명당 값, 조절 단위로 내림.
    /// </summary>
    public static class PurchaseCapUtil
    {
        public static int CurrentPopulation => PopulationManager.Instance != null ? PopulationManager.Instance.CurrentPopulation : 0;

        public static int Cap(int baseAmount, float perPerson, int step) => Cap(baseAmount, perPerson, step, CurrentPopulation);

        public static int Cap(int baseAmount, float perPerson, int step, int population)
        {
            step = Mathf.Max(1, step);
            long raw = (long)Mathf.Max(0, baseAmount) + (long)Mathf.FloorToInt(Mathf.Max(0, population) * Mathf.Max(0f, perPerson));
            int capped = (int)System.Math.Min(raw, int.MaxValue / 2);
            return capped / step * step;
        }

        /// <summary>0 ~ cap 안에서 step 단위로 맞춤 (반올림, cap을 넘으면 한 단계 내림)</summary>
        public static int Snap(int amount, int cap, int step)
        {
            step = Mathf.Max(1, step);
            int clamped = Mathf.Clamp(amount, 0, Mathf.Max(0, cap));
            int snapped = Mathf.RoundToInt((float)clamped / step) * step;
            if (snapped > cap) snapped -= step;
            return Mathf.Max(0, snapped);
        }
    }
}
