using NUnit.Framework;
using UnityEngine;
using InfraTown.EventSystem;

namespace InfraTown.Tests
{
    /// <summary>인물 그림 (사용자 제공 2026-12-16, 배경 제거본 — Resources/Portraits): 씬에 그림을 넣지 않아도 이름으로 붙는다</summary>
    public class DialoguePortraitTests
    {
        [TestCase("비서")]
        [TestCase("이장님")]
        [TestCase("마을 꼬마")]
        [TestCase("젊은 부부")]
        public void 인물_이름으로_기본_그림을_찾는다(string speaker)
        {
            var sprite = DialogueEventManager.LoadDefaultPortrait(speaker);
            Assert.IsNotNull(sprite, $"{speaker} 그림 없음 (Resources/{DialogueEventManager.DefaultPortraitFiles[speaker]})");
            Assert.Greater(sprite.texture.height, sprite.texture.width, "전신 세로 그림");
        }

        [Test]
        public void 씬의_인물_목록에_그림이_비어_있으면_기본_그림을_쓰고_주인공과_모르는_이름은_없다()
        {
            var go = new GameObject("dlg");
            try
            {
                var m = go.AddComponent<DialogueEventManager>();
                Assert.IsNotNull(m.GetCharacterPortrait("비서"));
                Assert.AreSame(DialogueEventManager.LoadDefaultPortrait("이장님"), m.GetCharacterPortrait("이장님"));
                Assert.IsNull(m.GetCharacterPortrait("주인공"), "주인공은 그림 없음");
                Assert.IsNull(m.GetCharacterPortrait("주민"), "주민은 아직 그림 없음");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
