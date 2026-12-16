using UnityEngine;

namespace InfraTown.UI
{
    internal sealed partial class ConstructionHelpDemo
    {
        private static readonly Color StepInk = new Color32(39, 55, 36, 255);
        private static readonly Color StepGrass = new Color32(119, 147, 84, 255);
        private static readonly Color StepCream = new Color32(248, 228, 177, 255);
        private static readonly Color StepOrange = new Color32(255, 169, 82, 255);
        private static readonly Color StepRust = new Color32(172, 72, 53, 255);
        private static readonly Color StepBlue = new Color32(88, 152, 203, 255);
        private static readonly Color ConstructionPreviewTint = new Color(.55f, .72f, 1f);
        private static readonly Color DemolitionPreviewTint = new Color(1f, .5f, .45f);
        private static readonly string[] RoadShapes = { "직선", "곡선", "T자", "십자", "막다른 길" };

        private int RoadVariant => Mathf.Clamp(Mathf.FloorToInt((elapsed - 4f) / 1.15f), 0, RoadShapes.Length - 1);
        private int WeeksLeft(int initial) => initial - Mathf.Clamp(Mathf.FloorToInt((elapsed - 1f) / 1.6f), 0, initial);

        private void UpdateCaptions()
        {
            if (mode == HelpDemo.Demolition)
            {
                UpdateDemolitionCaption();
                return;
            }
            if (!HasStepLabels) return;

            var (title, detail) = mode switch
            {
                HelpDemo.RotationAndVariants => elapsed < 1f ? ("건물 미리보기", "입구의 방향을 확인하세요.")
                    : elapsed < 2.5f ? ("Q 키로 회전", "입구가 90도 돌아가요.")
                    : elapsed < 4f ? ("E 키로 회전", "반대쪽으로 90도 돌아가요.")
                    : ("R 키로 도로 모양 바꾸기", $"선택한 도로 모양  {RoadShapes[RoadVariant]}"),
                HelpDemo.ConstructionDuration => WeeksLeft(2) > 0
                    ? ("주택 공사 중", $"완공까지 {WeeksLeft(2)}주 / 도로는 바로 완성")
                    : ("주택 완공", "이제 마을의 수용 인구가 늘어나요."),
                HelpDemo.BulkDemolition => BulkCaption(),
                _ => WeeksLeft(1) > 0
                    ? ("주택 철거 중", $"자리가 비기까지 {WeeksLeft(1)}주 / 도로는 바로 철거")
                    : ("철거 완료", "빈 칸에 새 건물을 지을 수 있어요.")
            };
            if (StepTitle.text != title) StepTitle.text = title;
            if (StepDetail.text != detail) StepDetail.text = detail;
        }

        private (string Title, string Detail) BulkCaption()
        {
            if (elapsed < 1.2f) return ("건설 바에서 철거 선택", "일괄 철거 모드를 켜요.");
            if (elapsed < 3.6f) return ("클릭하고 끌어서 건물 고르기", "고른 건물은 주황색으로 표시돼요.");
            if (elapsed < 5.6f || elapsed >= 7.9f && elapsed < 9.8f)
                return ("철거할 건물 3개", "선택 바에서 철거하기를 누르세요.");
            if (elapsed < 7.9f) return ("확인창에서 유지하기", "창이 닫혀도 고른 건물은 그대로예요.");
            if (elapsed < 10.8f) return ("확인창에서 철거하기", "고른 건물의 철거를 시작해요.");
            return ("일괄 철거 시작", "철거 모드가 닫히고 건물이 붉게 표시돼요.");
        }

        private void DrawStepScene(HelpIllustration art)
        {
            art.Box(18, 272, 724, 54, StepInk);
            art.Box(18, 62, 724, 46, StepInk);
            switch (mode)
            {
                case HelpDemo.RotationAndVariants:
                    DrawRotationAndVariants(art);
                    break;
                case HelpDemo.BulkDemolition:
                    DrawBulkDemolition(art);
                    break;
                case HelpDemo.ConstructionDuration:
                case HelpDemo.DemolitionDuration:
                    DrawTimedBuildings(art, mode == HelpDemo.DemolitionDuration);
                    break;
            }
        }

        private void DrawRotationAndVariants(HelpIllustration art)
        {
            var center = new Vector2(380, 186);
            art.Box(292, 111, 176, 150, StepInk);
            art.Box(296, 115, 168, 142, StepGrass);
            if (elapsed >= 4f)
            {
                DrawRoadShape(art, center, RoadVariant);
                return;
            }

            float quarterTurn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 1.48f, elapsed))
                - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 2.98f, elapsed));
            float angle = quarterTurn * Mathf.PI / 2f;
            var right = new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle));
            var front = new Vector2(right.y, -right.x);
            var a = center - right * 43 + front * 31;
            var b = center + right * 43 + front * 31;
            var c = center + right * 43 - front * 31;
            var d = center - right * 43 - front * 31;
            art.Quad(a, b, c, d, new Color32(204, 244, 167, 255));
            art.Line(center - right * 40, center + right * 40, 5, new Color32(77, 117, 51, 255));
            art.Line(center + front * 27 - right * 9, center + front * 27 + right * 9, 10, StepInk);
            art.Line(center + front * 37, center + front * 59, 4, StepCream);
            art.Triangle(center + front * 63, center + front * 52 + right * 8, center + front * 52 - right * 8, StepCream);
        }

        private static void DrawRoadShape(HelpIllustration art, Vector2 center, int shape)
        {
            Color edge = new Color32(77, 95, 49, 255);
            Color road = new Color32(213, 193, 150, 255);
            art.Line(center - Vector2.right * 83, shape == 4 ? center : center + Vector2.right * (shape == 1 ? 0 : 83), 35, edge);
            art.Line(center - Vector2.right * 83, shape == 4 ? center : center + Vector2.right * (shape == 1 ? 0 : 83), 28, road);
            if (shape is 1 or 2 or 3)
            {
                art.Line(center, center + Vector2.up * 70, 35, edge);
                art.Line(center, center + Vector2.up * 70, 28, road);
                art.Box(center.x - 14, center.y - 14, 28, 28, road);
                if (shape == 3) art.Line(center, center - Vector2.up * 70, 28, road);
            }
            if (shape == 4) art.Disc(center, 19, road);
        }

        private void DrawTimedBuildings(HelpIllustration art, bool demolishing)
        {
            int weeks = demolishing ? 1 : 2;
            int remaining = WeeksLeft(weeks);
            Color indicator = demolishing ? StepRust : StepBlue;
            OutlineTile(art, 1, remaining == 0 ? StepCream : indicator);
            OutlineTile(art, 3, StepCream);
            if (!demolishing || remaining > 0)
            {
                Color tint = remaining == 0 ? Color.white : demolishing ? DemolitionPreviewTint : ConstructionPreviewTint;
                House(art, 1, false, tint);
            }
            if (!demolishing || elapsed < 1f)
            {
                var road = TilePoint(3.5f, .5f);
                art.Line(road - Vector2.right * 60, road + Vector2.right * 60, 26, StepCream);
                art.Line(road - Vector2.right * 60, road + Vector2.right * 60, 18, new Color32(168, 145, 101, 255));
            }
            for (int i = 0; i < weeks; i++)
            {
                float x = 218 + (i - (weeks - 1) / 2f) * 28;
                art.Disc(new Vector2(x, 247), 9, StepInk);
                art.Disc(new Vector2(x, 247), 6, i < weeks - remaining ? StepCream : indicator);
            }
        }

        private void DrawBulkDemolition(HelpIllustration art)
        {
            bool confirmed = elapsed >= 10.8f;
            bool confirmationOpen = elapsed is >= 5.6f and < 7.9f or >= 9.8f and < 10.8f;
            float drag = Mathf.InverseLerp(1.85f, 3.5f, elapsed);
            for (int column = 1; column <= 3; column++)
            {
                bool selected = elapsed >= 1.55f && (column == 1 || drag >= (column - 1) * .5f);
                House(art, column, false, confirmed ? DemolitionPreviewTint : null);
                if (selected && !confirmed) OutlineTile(art, column, StepOrange);
            }
            if (elapsed is >= 1.85f and < 3.6f)
            {
                Vector2 bottom = TilePoint(1f, 0f);
                Vector2 end = Vector2.Lerp(bottom, TilePoint(4f, 1f), drag);
                art.Box(bottom.x, bottom.y, end.x - bottom.x, end.y - bottom.y, new Color(1f, .62f, .24f, .19f));
                art.Line(new Vector2(bottom.x, end.y), end, 2, StepOrange);
                art.Line(end, new Vector2(end.x, bottom.y), 2, StepOrange);
                Cursor(art, end.x, end.y);
            }
            if (confirmationOpen)
            {
                art.Box(590, 125, 146, 113, StepInk);
                art.Box(594, 129, 138, 105, StepCream);
                art.Box(606, 206, 114, 16, StepInk);
                art.Box(606, 150, 51, 29, StepGrass);
                art.Box(669, 150, 51, 29, StepRust);
                Cursor(art, elapsed < 7.9f ? 628 : 692, 170);
            }
            else if (elapsed < 1.2f || elapsed is >= 3.6f and < 10.8f)
            {
                art.Box(590, 125, 146, 46, StepInk);
                art.Box(601, 134, 68, 28, StepRust);
                art.Box(678, 134, 47, 28, StepGrass);
                Cursor(art, 634, 154);
            }
        }
    }
}
