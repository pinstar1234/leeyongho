using NUnit.Framework;
using UnityEngine;
using InfraTown.EventSystem;

namespace InfraTown.Tests
{
    /// <summary>사용자 요청 2026-12-16: 한 문장이 끝나면 줄바꿈, 주인공이 말할 때 상대 그림 숨김</summary>
    public class DialogueTextTests
    {
        [Test]
        public void 문장이_끝나면_줄을_바꾼다()
        {
            Assert.AreEqual("소방서가 건설되었습니다.\n이제 불이 나더라도 금방 출동할 겁니다.",
                DialogueText.BreakSentences("소방서가 건설되었습니다. 이제 불이 나더라도 금방 출동할 겁니다."));
            Assert.AreEqual("안녕?\n무슨 일이니?", DialogueText.BreakSentences("안녕? 무슨 일이니?"));
            Assert.AreEqual("으...\n공부는 싫어요", DialogueText.BreakSentences("으... 공부는 싫어요"));
            Assert.AreEqual("이런 이야기가 들립니다.\n\"병원이 멀어요.\"\n그렇답니다.",
                DialogueText.BreakSentences("이런 이야기가 들립니다. \"병원이 멀어요.\" 그렇답니다."));
        }

        [Test]
        public void 이미_줄을_바꿨거나_한_문장이면_그대로()
        {
            Assert.AreEqual("그래, 알았어.\n조만간 지어 줄게", DialogueText.BreakSentences("그래, 알았어.\n조만간 지어 줄게"));
            Assert.AreEqual("학교를 지어 주세요.", DialogueText.BreakSentences("학교를 지어 주세요."));
            Assert.AreEqual("전력 1.5배", DialogueText.BreakSentences("전력 1.5배"));
            Assert.AreEqual("", DialogueText.BreakSentences(null));
        }

        [Test]
        public void 대화창에_보이는_문장도_줄바꿈되고_주인공_차례에는_상대_그림이_숨는다()
        {
            var world = new TestWorld();
            try
            {
                var dm = world.CreateManager<DialogueEventManager>();
                dm.OnLineShown += (l, i, n) => { }; // 대화창 UI가 있는 것처럼 (없으면 콘솔에만 내고 바로 끝남)
                dm.ProtagonistName = "주인공";
                var kid = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.zero);
                dm.Play(DialogueData.Create("t", true, false,
                    new DialogueLine("마을 꼬마", "안녕하세요. 아저씨", null, kid),
                    new DialogueLine("주인공", "안녕? 무슨 일이니?")));
                dm.RevealCurrentLine();
                Assert.AreEqual("안녕하세요.\n아저씨", dm.GetCurrentText());
                Assert.AreEqual(dm.GetCurrentText(), dm.GetVisibleText());
                Assert.AreEqual(kid, dm.RightPortrait, "꼬마가 말할 때는 꼬마 그림");

                dm.Next();
                Assert.AreEqual(DialogueSide.Left, dm.CurrentSide);
                Assert.IsNull(dm.RightPortrait, "주인공이 말할 때 꼬마 그림이 남아 있으면 꼬마가 말하는 것처럼 보임");
                Assert.AreEqual("마을 꼬마", dm.RightSpeakerName);

                dm.LineBreakPerSentence = false;
                Assert.AreEqual("안녕? 무슨 일이니?", dm.GetCurrentText());
            }
            finally { world.Dispose(); }
        }
    }
}
