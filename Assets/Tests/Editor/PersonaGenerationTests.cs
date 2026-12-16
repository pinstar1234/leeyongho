using System.Linq;
using NUnit.Framework;
using InfraTown.Tests.Playtest;

namespace InfraTown.Tests
{
    /// <summary>자동 플레이 성향 세대 (자체 QA 2026-12-16 사용자 요청: 10회차마다 기본 성향 1~10을 뺀 성향을 30~40개로 새로 만들고,
    /// 5~10개씩 묶어 묶음마다 바꿔 보는 조건을 무작위로 고름)</summary>
    public class PersonaGenerationTests
    {
        [Test]
        public void 세대마다_성향은_30에서_40개이고_묶음은_5에서_10개다()
        {
            for (int gen = 1; gen <= 20; gen++)
            {
                var names = PlaytestRunner.DescribeGeneration(gen);
                Assert.That(names.Count, Is.InRange(30, 40), $"{gen}세대 성향 수");
                var groups = names.Select(n => n.Substring(0, n.IndexOf('('))).GroupBy(g => g).Select(g => g.Count()).ToList();
                Assert.That(groups.All(c => c >= 5 && c <= 10), $"{gen}세대 묶음 크기 {string.Join(",", groups)}");
            }
        }

        [Test]
        public void 묶음_안에서_바꾸지_않는_조건은_모두_같다()
        {
            for (int gen = 1; gen <= 10; gen++)
            {
                var names = PlaytestRunner.DescribeGeneration(gen);
                var t = PlaytestRunner.GenerationTraits(gen);
                int start = 0;
                while (start < names.Count)
                {
                    string label = names[start].Substring(0, names[start].IndexOf(')') + 1);
                    int end = start;
                    while (end < names.Count && names[end].StartsWith(label)) end++;
                    int varied = label.Substring(label.IndexOf("바꿈: ") + 4).TrimEnd(')').Split('·').Length;
                    Assert.That(varied, Is.InRange(5, 10), $"{gen}세대 {label}");
                    int same = 0;
                    for (int a = 0; a < t.GetLength(1); a++)
                    {
                        bool allSame = true;
                        for (int i = start + 1; i < end; i++) if (t[i, a] != t[start, a]) allSame = false;
                        if (allSame) same++;
                    }
                    Assert.That(same, Is.GreaterThanOrEqualTo(t.GetLength(1) - varied), $"{gen}세대 {label}: 고정 조건이 묶음 안에서 같아야 함");
                    start = end;
                }
            }
        }

        [Test]
        public void 같은_세대는_항상_같은_성향이고_세대가_다르면_달라진다()
        {
            CollectionAssert.AreEqual(PlaytestRunner.DescribeGeneration(3), PlaytestRunner.DescribeGeneration(3));
            CollectionAssert.AreNotEqual(PlaytestRunner.DescribeGeneration(1), PlaytestRunner.DescribeGeneration(2));
            Assert.AreEqual(27, PlaytestRunner.DescribeGeneration(0).Count, "0세대는 코드의 고정 표(11~37)");
        }
    }
}
