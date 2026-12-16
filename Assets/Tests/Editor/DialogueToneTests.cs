using System.Linq;
using NUnit.Framework;
using UnityEngine;
using InfraTown.EventSystem;
using InfraTown.Services;

namespace InfraTown.Tests
{
    /// <summary>인물 말투 (사용자 지정 2026-12-16) — 코드 기본 대사</summary>
    public class DialogueToneTests
    {
        private GameObject _go;
        private DialogueTriggers _triggers;

        [SetUp] public void SetUp() { _go = new GameObject("tone"); _triggers = _go.AddComponent<DialogueTriggers>(); }
        [TearDown] public void TearDown() { Object.DestroyImmediate(_go); }

        [Test]
        public void 비서는_항상_습니다_말투()
        {
            foreach (ServiceType t in new[] { ServiceType.Hospital, ServiceType.School, ServiceType.FireStation, ServiceType.Police })
            {
                var lines = _triggers.DefaultComplaint(t).Concat(_triggers.DefaultInstalled(t, 1));
                foreach (var l in lines.Where(l => l.speaker == "비서"))
                    Assert.IsTrue(l.text.EndsWith("니다.") || l.text.EndsWith("니다"), $"{t}: {l.text}");
            }
        }

        [Test]
        public void 이장님은_지은_필수_시설이_늘수록_너그러워진다()
        {
            string first = _triggers.DefaultInstalled(ServiceType.Hospital, 1).First(l => l.speaker == "이장님").text;
            string last = _triggers.DefaultInstalled(ServiceType.Police, 4).First(l => l.speaker == "이장님").text;
            StringAssert.Contains("두고 보겠네", first);
            StringAssert.Contains("고맙네", last);
        }

        [Test]
        public void 시설마다_다른_인물이_불만을_말한다()
        {
            Assert.IsTrue(_triggers.DefaultComplaint(ServiceType.Hospital).Any(l => l.speaker == DialogueTriggers.CoupleSpeaker));
            Assert.IsTrue(_triggers.DefaultComplaint(ServiceType.School).Any(l => l.speaker == DialogueTriggers.KidSpeaker));
            Assert.IsTrue(_triggers.DefaultComplaint(ServiceType.FireStation).Any(l => l.speaker == "이장님" && l.text.Contains("서울 양반")));
            Assert.IsTrue(_triggers.DefaultComplaint(ServiceType.Police).Any(l => l.speaker == DialogueTriggers.CoupleSpeaker));
        }

        [Test]
        public void 받침에_맞는_조사()
        {
            Assert.AreEqual("을", DialogueTriggers.ObjectParticle("병원"));
            Assert.AreEqual("를", DialogueTriggers.ObjectParticle("학교"));
            Assert.AreEqual("이", InfraTown.Satisfaction.DefeatTips.SubjectParticle("경찰서, 병원"));
            Assert.AreEqual("가", InfraTown.Satisfaction.DefeatTips.SubjectParticle("학교"));
        }
    }
}
