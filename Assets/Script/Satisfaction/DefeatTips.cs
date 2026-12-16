using System.Collections.Generic;
using System.Text;
using InfraTown.Services;

namespace InfraTown.Satisfaction
{
    /// <summary>지난 만족도 계산에서 원인별로 주택 평균 몇 점이 깎였는지 (SatisfactionManager.LastPenaltyBreakdown)</summary>
    public struct PenaltyBreakdown
    {
        public float missingFacilities; // 필수 시설 미설치 누적 감점
        public float gas;               // 가스 부족
        public float power;             // 전기 끊긴 주택 평균 + 전면 정전
        public float nimby;             // 불쾌 시설(축사·매립지 등) 반경 안 주택 평균
        public float overCapacity;      // 집보다 주민이 많음

        public void Add(PenaltyBreakdown o)
        {
            missingFacilities += o.missingFacilities; gas += o.gas; power += o.power; nimby += o.nimby; overCapacity += o.overCapacity;
        }
    }

    /// <summary>
    /// 돈 때문에 졌을 때 무엇이 돈을 먹었는지 (자체 QA 2026-12-16 — 유지비가 지원금보다 큰 마을, 전력·가스를 쓰는 양의 2배씩 사는 마을에
    /// '건설에 다 쓰지 말라'는 팁만 나와 실제 원인과 맞지 않았음)
    /// </summary>
    public enum MoneyShortReason
    {
        General,    // 건설에 다 써서 정산 때 돈이 없음
        Upkeep,     // 유지비만으로 지원금을 넘음 → 남는 건물 철거
        Overbuying, // 전력·가스를 쓰는 양보다 훨씬 많이 삼 → 구매량 줄이기
    }

    /// <summary>배드엔딩 원인 (사용자 기획 2026-12-16 — 왜 졌는지 팁으로 짧게 알려 줌)</summary>
    public enum DefeatCause
    {
        None,
        MissingFacilities, // 필수 시설을 늦게 지음
        GasShortage,       // 가스 구매량 부족 (계절)
        PowerShortage,     // 전력 구매량 부족·전신주 범위 밖
        Nimby,             // 불쾌 시설이 집 가까이
        OverCapacity,      // 집이 모자람
        Money,             // 돈이 없어 전력·가스를 못 삼
    }

    /// <summary>
    /// 배드엔딩 팁 문구 (한 줄). 패배가 쌓인 최근 나쁨 주들 동안 가장 많이 깎은 원인으로 고른다.
    /// 전력·가스가 원인인데 그때 돈이 모자라 다 못 샀으면 '돈'으로 본다
    /// </summary>
    public static class DefeatTips
    {
        public static DefeatCause Pick(PenaltyBreakdown sum, bool moneyShort)
        {
            var cause = DefeatCause.None;
            float best = 0.01f;
            void Try(DefeatCause c, float v) { if (v > best) { best = v; cause = c; } }
            Try(DefeatCause.MissingFacilities, sum.missingFacilities);
            Try(DefeatCause.GasShortage, sum.gas);
            Try(DefeatCause.PowerShortage, sum.power);
            Try(DefeatCause.Nimby, sum.nimby);
            Try(DefeatCause.OverCapacity, sum.overCapacity);
            if (moneyShort && (cause == DefeatCause.GasShortage || cause == DefeatCause.PowerShortage)) cause = DefeatCause.Money;
            return cause;
        }

        /// <summary>원인별 한 줄 팁 — 비서가 담백하게 말하는 말투 (사용자 지정 2026-12-16). missing은 그때 없던 필수 시설 (문구에 이름을 넣음)</summary>
        public static string GetTip(DefeatCause cause, IList<ServiceType> missing = null)
        {
            switch (cause)
            {
                case DefeatCause.MissingFacilities:
                    string names = missing != null && missing.Count > 0 ? Names(missing) : "필수 시설";
                    return $"{names}{SubjectParticle(names)} 없어 주민 불만이 쌓였습니다. 필수 시설은 지을 수 있게 되면 바로 짓는 편이 좋습니다.";
                case DefeatCause.GasShortage:
                    return "가스가 모자랐습니다. 가을과 겨울에는 가스를 많이 쓰니, 종합 현황에서 다음 달 구매량을 미리 늘려 두시는 편이 좋습니다.";
                case DefeatCause.PowerShortage:
                    return "전기가 들어가지 않는 집이 많았습니다. 전봇대 범위를 살피고, 여름에는 전력 구매량을 미리 늘려 두시는 편이 좋습니다.";
                case DefeatCause.Nimby:
                    return "축사나 매립지 같은 시설이 집과 너무 가까웠습니다. 주택에서 멀리 떨어진 곳에 짓는 편이 좋습니다.";
                case DefeatCause.OverCapacity:
                    return "집보다 주민이 많았습니다. 주민이 늘기 전에 주택을 넉넉히 지어 두시는 편이 좋습니다.";
                case DefeatCause.Money:
                    return "돈이 모자라 전기와 가스를 다 사지 못했습니다. 건설에 다 쓰지 말고 다음 정산 때 쓸 돈을 남겨 두시는 편이 좋습니다.";
                default:
                    return "주민 만족도가 오래 낮았습니다. 종합 현황에서 주민들이 무엇을 불편해하는지 먼저 살펴보시는 편이 좋습니다.";
            }
        }

        /// <summary>쓰는 양 대비 이 배율보다 많이 사면 '많이 산다'로 봄 (임시값)</summary>
        public const float OverbuyingRatio = 1.4f;

        /// <summary>돈 부족의 주된 원인: 유지비 ≥ 지원금이면 유지비, 아니면 전력·가스 구매량이 다음 달 사용량의 1.4배를 넘고 그 초과분 값이 크면 과다 구매</summary>
        public static MoneyShortReason PickMoneyReason(int maintenance, int subsidy, int powerTarget, int powerNeed, int gasTarget, int gasNeed)
        {
            if (maintenance > 0 && maintenance >= subsidy) return MoneyShortReason.Upkeep;
            bool overPower = powerNeed > 0 && powerTarget > powerNeed * OverbuyingRatio;
            bool overGas = gasNeed > 0 && gasTarget > gasNeed * OverbuyingRatio;
            return overPower || overGas ? MoneyShortReason.Overbuying : MoneyShortReason.General;
        }

        /// <summary>돈 때문에 졌을 때 원인에 맞춘 한 줄 (비서 말투)</summary>
        public static string GetMoneyTip(MoneyShortReason reason)
        {
            switch (reason)
            {
                case MoneyShortReason.Upkeep:
                    return "건물 유지비가 지원금보다 많아 전기와 가스를 살 돈이 남지 않았습니다. 쓰지 않는 건물을 철거해 유지비를 줄이시는 편이 좋습니다.";
                case MoneyShortReason.Overbuying:
                    return "전기와 가스를 쓰는 양보다 훨씬 많이 사느라 돈이 모자랐습니다. 종합 현황에서 구매량을 쓰는 만큼으로 줄이시는 편이 좋습니다.";
                default:
                    return GetTip(DefeatCause.Money);
            }
        }

        /// <summary>받침이 있으면 '이', 없으면 '가'</summary>
        public static string SubjectParticle(string word)
        {
            if (string.IsNullOrEmpty(word)) return "이(가)";
            char c = word[word.Length - 1];
            if (c < 0xAC00 || c > 0xD7A3) return "이(가)";
            return (c - 0xAC00) % 28 == 0 ? "가" : "이";
        }

        private static string Names(IList<ServiceType> list)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(Name(list[i]));
            }
            return sb.ToString();
        }

        public static string Name(ServiceType t)
        {
            switch (t)
            {
                case ServiceType.Hospital: return "병원";
                case ServiceType.School: return "학교";
                case ServiceType.FireStation: return "소방서";
                case ServiceType.Police: return "경찰서";
                default: return t.ToString();
            }
        }
    }
}
