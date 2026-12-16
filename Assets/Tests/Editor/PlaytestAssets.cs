using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using InfraTown.Building;

namespace InfraTown.Tests.Playtest
{
    /// <summary>
    /// 에셋·UI 오류 검사 (-Mode assets, 자체 QA 2026-12-16 사용자 요청 — 기능 버그 말고 에셋·UI 문제도 확인).
    /// 실행 중인 씬과 프로젝트의 건물 데이터를 훑어 본다. 씬·에셋은 바꾸지 않는다 (읽기만).
    ///  ❌(실패): 빠진 스크립트, 끊긴 참조(Missing), 건물 데이터의 프리팹 없음, 오류 셰이더(분홍) 머티리얼, 글꼴이 없는 글자 상자
    ///  ⚠(경고): 글자 넘침, 화면 밖 버튼, 서로 겹친 버튼, 그림 없는 Image, 콜라이더 없는 건물 프리팹(클릭 안 됨), 프리팹 크기와 칸 크기 차이, 아이콘 없음
    /// </summary>
    public static partial class PlaytestRunner
    {
        private const int MaxListed = 25; // 항목마다 보고서에 적는 최대 개수

        private static IEnumerator AssetScenario()
        {
            yield return Frames(10); // UI가 Start에서 만드는 것까지 기다림
            Section("A1. 씬 오브젝트 — 빠진 스크립트·끊긴 참조");
            CheckSceneObjects();
            Section("A2. UI — 글꼴·글자 넘침·화면 밖·겹침·빈 그림");
            CheckUi();
            Section("A3. 건물 데이터·프리팹 (프로젝트 전체 BuildingData)");
            CheckBuildingAssets();
            Section("A4. 머티리얼 — 씬 렌더러의 오류 셰이더");
            CheckMaterials();
        }

        private static List<GameObject> AllSceneObjects()
        {
            var list = new List<GameObject>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (!s.isLoaded) continue;
                foreach (var root in s.GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true)) list.Add(t.gameObject);
            }
            return list;
        }

        private static string PathOf(Transform t)
        {
            var names = new List<string>();
            for (var c = t; c != null; c = c.parent) names.Add(c.name);
            names.Reverse();
            return string.Join("/", names);
        }

        private static void ListSome(string title, List<string> items, bool fail)
        {
            if (items.Count == 0) { Check($"{title} — 없음", true); return; }
            if (fail) Check(title, false, $"{items.Count}개");
            else Note($"⚠ {title} — {items.Count}개");
            foreach (var s in items.Distinct().Take(MaxListed)) Report.Add($"  - `{s}`");
            if (items.Distinct().Count() > MaxListed) Report.Add($"  - … 외 {items.Distinct().Count() - MaxListed}개");
        }

        private static void CheckSceneObjects()
        {
            var objs = AllSceneObjects();
            Note($"씬 오브젝트 {objs.Count}개 검사");
            var missingScripts = new List<string>();
            var missingRefs = new List<string>();
            foreach (var go in objs)
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go) > 0) missingScripts.Add(PathOf(go.transform));
                foreach (var c in go.GetComponents<Component>())
                {
                    if (c == null) continue;
                    var so = new SerializedObject(c);
                    var it = so.GetIterator();
                    while (it.NextVisible(true))
                    {
                        // 참조가 저장돼 있는데(인스턴스 ID가 있음) 대상이 사라진 것 = 인스펙터의 'Missing'
                        if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                            missingRefs.Add($"{PathOf(go.transform)} ({c.GetType().Name}.{it.propertyPath})");
                    }
                }
            }
            ListSome("빠진 스크립트(Missing Script)가 붙은 오브젝트", missingScripts, true);
            ListSome("끊긴 참조(Missing)", missingRefs, true);
        }

        private static void CheckUi()
        {
            var texts = Object.FindObjectsOfType<TMP_Text>(true);
            var noFont = new List<string>();
            var missingGlyph = new List<string>();
            var overflow = new List<string>();
            foreach (var t in texts)
            {
                string path = PathOf(t.transform);
                if (t.font == null) { noFont.Add(path); continue; }
                string text = t.text ?? "";
                if (text.Length > 0 && !t.font.HasCharacters(StripTags(text), out uint[] missing, true, false) && missing != null && missing.Length > 0)
                    missingGlyph.Add($"{path} — 없는 글자: {string.Join(" ", missing.Distinct().Select(u => $"'{char.ConvertFromUtf32((int)u)}'(U+{u:X4})"))}");
                if (t.isActiveAndEnabled && text.Length > 0)
                {
                    t.ForceMeshUpdate();
                    if (t.isTextOverflowing) overflow.Add($"{path} — \"{Shorten(text)}\"");
                }
            }
            Note($"글자 상자 {texts.Length}개 검사");
            ListSome("글꼴(Font Asset)이 비어 있는 글자 상자", noFont, true);
            ListSome("글꼴에 없는 글자가 들어 있는 글자 상자 (빈칸으로 보임)", missingGlyph, false);
            ListSome("글자가 상자 밖으로 넘침 (켜져 있는 것)", overflow, false);

            // 화면 밖·겹친 버튼 (켜져 있고 누를 수 있는 것, 화면에 그려지는 캔버스)
            var sels = Object.FindObjectsOfType<Selectable>(false).Where(s => s.isActiveAndEnabled && s.interactable).ToList();
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            var offscreen = new List<string>();
            var rects = new List<(Selectable s, Rect r)>();
            foreach (var s in sels)
            {
                var rt = s.transform as RectTransform;
                var canvas = s.GetComponentInParent<Canvas>();
                if (rt == null || canvas == null || !canvas.isActiveAndEnabled) continue;
                var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                var a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                var b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                var r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                if (r.width < 1f || r.height < 1f) continue; // 크기 0 (애니메이션 대기 등)
                if (!r.Overlaps(screen)) offscreen.Add($"{PathOf(s.transform)} — 화면 완전히 밖");
                else if (r.xMin < -1 || r.yMin < -1 || r.xMax > screen.width + 1 || r.yMax > screen.height + 1) offscreen.Add($"{PathOf(s.transform)} — 일부가 화면 밖");
                rects.Add((s, r));
            }
            var overlaps = new List<string>();
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    var (s1, r1) = rects[i]; var (s2, r2) = rects[j];
                    if (s1.transform.IsChildOf(s2.transform) || s2.transform.IsChildOf(s1.transform)) continue;
                    if (s1 is Scrollbar || s2 is Scrollbar || s1 is Slider || s2 is Slider) continue;
                    var inter = Rect.MinMaxRect(Mathf.Max(r1.xMin, r2.xMin), Mathf.Max(r1.yMin, r2.yMin), Mathf.Min(r1.xMax, r2.xMax), Mathf.Min(r1.yMax, r2.yMax));
                    if (inter.width <= 0 || inter.height <= 0) continue;
                    float ratio = inter.width * inter.height / Mathf.Min(r1.width * r1.height, r2.width * r2.height);
                    if (ratio >= 0.3f) overlaps.Add($"{PathOf(s1.transform)} ↔ {PathOf(s2.transform)} ({ratio:P0} 겹침)");
                }
            Note($"켜진 버튼·입력 {rects.Count}개 검사 (화면 {Screen.width}x{Screen.height})");
            ListSome("화면 밖으로 나간 버튼·입력", offscreen, false);
            ListSome("서로 30% 이상 겹친 버튼·입력 (누를 때 엉뚱한 쪽이 눌릴 수 있음)", overlaps, false);

            var images = Object.FindObjectsOfType<Image>(false).Where(im => im.isActiveAndEnabled && im.sprite == null && im.color.a > 0.05f
                && im.GetComponent<Mask>() == null && im.GetComponentInParent<Canvas>() != null).ToList();
            // 단색 바탕은 일부러 그림 없이 쓰기도 하므로 경고만, 버튼 그래픽인 것만 따로
            var buttonNoSprite = images.Where(im => im.GetComponent<Selectable>() != null).Select(im => PathOf(im.transform)).ToList();
            ListSome("그림(Sprite)이 없는 버튼 이미지 (흰 사각형으로 보임)", buttonNoSprite, false);
        }

        private static void CheckBuildingAssets()
        {
            var guids = AssetDatabase.FindAssets("t:BuildingData");
            var datas = guids.Select(g => AssetDatabase.LoadAssetAtPath<BuildingData>(AssetDatabase.GUIDToAssetPath(g))).Where(d => d != null).ToList();
            Note($"건물 데이터 {datas.Count}개 (`{string.Join("`, `", datas.Select(d => d.name))}`)");
            var noPrefab = new List<string>(); var noCollider = new List<string>(); var sizeOff = new List<string>();
            var noIcon = new List<string>(); var badVariant = new List<string>(); var validate = new List<string>();
            const float tile = 2f;
            foreach (var d in datas)
            {
                string path = AssetDatabase.GetAssetPath(d);
                if (path.Contains("/Test/")) continue; // 초기 테스트용 데이터는 뺌
                if (d.buildingPrefab == null) { noPrefab.Add($"{d.name} ({d.buildingName})"); continue; }
                if (d.buildingIcon == null) noIcon.Add(d.name);
                if (d.buildingPrefab.GetComponentsInChildren<Collider>(true).Length == 0) noCollider.Add($"{d.name} → {d.buildingPrefab.name}");
                var rends = d.buildingPrefab.GetComponentsInChildren<Renderer>(true);
                if (rends.Length > 0)
                {
                    var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
                    var cells = d.GridSize;
                    float wantX = cells.x * tile, wantZ = cells.y * tile;
                    float rx = b.size.x / wantX, rz = b.size.z / wantZ;
                    // 회전된 프리팹도 있어 가로·세로 중 큰 쪽 기준, 칸의 60%~140% 밖이면 경고
                    float big = Mathf.Max(rx, rz), small = Mathf.Min(rx, rz);
                    if (big > 1.4f || big < 0.6f) sizeOff.Add($"{d.name} — 모델 {b.size.x:F1}x{b.size.z:F1}m, 칸 {wantX:F0}x{wantZ:F0}m");
                }
                if (d.variants != null)
                    for (int i = 0; i < d.variants.Count; i++)
                        if (d.variants[i] == null || (d.variants[i].prefab == null && d.buildingPrefab == null)) badVariant.Add($"{d.name} 모양 {i}"); // 모양 프리팹을 비우면 buildingPrefab을 쓰므로 그것까지 없을 때만
                var problems = d.Validate(false);
                if (problems != null) foreach (var p in problems) validate.Add($"{d.name}: {p}");
            }
            ListSome("설치 프리팹이 비어 있는 건물 데이터 (설치하면 돈만 빠지고 예외)", noPrefab, true);
            ListSome("모양(R키) 프리팹이 비어 있음", badVariant, true);
            ListSome("데이터 값 문제 (BuildingData.Validate)", validate, false);
            ListSome("콜라이더가 없는 건물 프리팹 (클릭 → 정보창·철거가 안 됨)", noCollider, false);
            ListSome("모델 크기가 차지하는 칸과 많이 다름 (옆 건물과 겹쳐 보이거나 너무 작음)", sizeOff, false);
            ListSome("건설 목록 아이콘이 없음", noIcon, false);
        }

        private static void CheckMaterials()
        {
            var bad = new List<string>(); var none = new List<string>();
            foreach (var r in Object.FindObjectsOfType<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) { none.Add(PathOf(r.transform)); continue; }
                    if (m.shader == null || m.shader.name == "Hidden/InternalErrorShader" || !m.shader.isSupported) bad.Add($"{PathOf(r.transform)} — {m.name} ({(m.shader != null ? m.shader.name : "셰이더 없음")})");
                }
            }
            ListSome("오류 셰이더(분홍색) 머티리얼", bad, true);
            ListSome("비어 있는 머티리얼 칸 (분홍색 또는 안 보임)", none, false);
        }

        private static string StripTags(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", "").Replace("\n", "").Replace("\r", "").Replace("\t", "").Replace(" ", "");

        private static string Shorten(string s)
        {
            s = StripTags(s).Replace("\n", " ");
            return s.Length > 30 ? s.Substring(0, 30) + "..." : s;
        }
    }
}
