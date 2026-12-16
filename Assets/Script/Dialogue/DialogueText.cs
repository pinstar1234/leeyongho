using System.Text.RegularExpressions;

namespace InfraTown.EventSystem
{
    /// <summary>
    /// 대사 문장 다듬기 (사용자 요청 2026-12-16: 여러 문장이 한 줄로 이어져 읽기 불편 → 한 문장이 끝나면 줄바꿈).
    /// 대화 에셋·코드 대사 모두 화면에 보여 줄 때만 바꾸고 원래 문장은 그대로 둔다.
    /// </summary>
    public static class DialogueText
    {
        // 문장 끝(. ? ! 와 '...' 포함, 뒤에 닫는 따옴표·괄호가 붙어도 됨) 다음 공백 → 줄바꿈. 이미 줄을 바꾼 곳·글 끝은 그대로
        private static readonly Regex SentenceEnd = new Regex(@"(?<end>[.?!]+[""'”’)\]]*)[ \t]+(?=\S)", RegexOptions.Compiled);

        /// <summary>문장이 끝날 때마다 줄을 바꾼 문장 (null이면 빈 문자열)</summary>
        public static string BreakSentences(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
            return SentenceEnd.Replace(text, m => m.Groups["end"].Value + "\n");
        }
    }
}
