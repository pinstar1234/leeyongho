using TMPro;

namespace InfraTown.Core
{
    /// <summary>
    /// 글자가 칸보다 길면 칸에 맞게 글자 크기를 줄인다 (자체 QA 2026-12-16: Map_Build HUD의 돈·전력·인구 칸이 좁아 '5,000 만 원' 등이 넘쳤음).
    /// 지금 글자 크기를 최대로 두고 그 minRatio배까지 줄어든다. 이미 자동 크기면 그대로.
    /// </summary>
    public static class TextFit
    {
        public static void ShrinkToFit(TMP_Text text, float minRatio = 0.5f)
        {
            if (text == null || text.enableAutoSizing) return;
            float size = text.fontSize;
            text.fontSizeMax = size;
            text.fontSizeMin = UnityEngine.Mathf.Max(1f, size * minRatio);
            text.enableAutoSizing = true;
        }
    }
}
