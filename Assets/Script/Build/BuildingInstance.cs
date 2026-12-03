using UnityEngine;
using System;

namespace InfraTown.Building
{
    /// <summary>건물 상태 (사용자 기획 2026-12-03: 공사·철거 기간)</summary>
    public enum BuildingPhase
    {
        Operating,
        UnderConstruction,
        Demolishing,
    }

    public class BuildingInstance : MonoBehaviour
    {
        public BuildingData Data { get; private set; }
        public Vector2Int OriginGridPos { get; private set; }

        /// <summary>설치 시 플레이어가 돌린 Y축 회전 (0/90/180/270, 프리팹 원래 회전 제외)</summary>
        public float RotationY { get; private set; }

        private float _lastRightClickTime = 0f;
        private const float DoubleClickThreshold = 0.3f; // 더블클릭 인정 시간 (0.3초)

        public static event Action<BuildingInstance> OnBuildingDestroyed;

        public void Init(BuildingData data, Vector2Int gridPos, float rotationY = 0f, int variantIndex = 0)
        {
            Data = data;
            OriginGridPos = gridPos;
            RotationY = rotationY;
            VariantIndex = data != null ? data.ClampVariant(variantIndex) : 0;
        }

        /// <summary>설치한 모양 번호 (BuildingData.variants, 모양이 하나면 0 — 2026-11-26 도로 모양)</summary>
        public int VariantIndex { get; private set; }

        /// <summary>설치한 모양 이름 (없으면 빈 문자열)</summary>
        public string VariantName => Data != null ? Data.GetVariantName(VariantIndex) : "";

        // ───────────────── 공사·철거 기간 (사용자 기획 2026-12-03, 기획서 3장) ─────────────────
        // 공사 중·철거 중에는 운영하지 않는다(수용 인구·전기·시설 효과·만족도·유지비에서 빠짐, GameLoopManager.OperationalBuildings).
        // 남은 주는 매주(GameLoopManager 주간 틱) 1씩 줄고 0이 되면 완공 / 철거 끝.

        /// <summary>운영 중 / 공사 중 / 철거 중</summary>
        public BuildingPhase Phase { get; private set; } = BuildingPhase.Operating;

        /// <summary>이번 공사·철거가 끝날 때까지 남은 주 (운영 중이면 0)</summary>
        public int WeeksRemaining { get; private set; }

        /// <summary>이번 공사·철거의 전체 주 수 (진행 막대용, 운영 중이면 0)</summary>
        public int PhaseTotalWeeks { get; private set; }

        /// <summary>공사·철거 진행률 0~1 (운영 중이면 1)</summary>
        public float PhaseProgress => PhaseTotalWeeks <= 0 ? 1f : 1f - (float)WeeksRemaining / PhaseTotalWeeks;

        /// <summary>운영 중인지 (공사·철거 중이 아님)</summary>
        public bool IsOperational => Phase == BuildingPhase.Operating;
        public bool IsUnderConstruction => Phase == BuildingPhase.UnderConstruction;
        public bool IsDemolishing => Phase == BuildingPhase.Demolishing;

        /// <summary>공사·철거가 시작되거나 끝나거나 한 주 진행됐을 때 (UI 진행 막대·연출용)</summary>
        public static event Action<BuildingInstance> OnPhaseChanged;

        /// <summary>공사가 끝나 운영을 시작함 (공사 기간이 0이면 설치하자마자) — 첫 설치 대사 등은 이것을 씀</summary>
        public static event Action<BuildingInstance> OnConstructionCompleted;

        // 임시 표시 (사용자 결정 2026-12-03: 모델·이펙트는 팀원 담당 — 머티리얼은 그대로 두고 색만 덮어씌움, 전봇대 정전 표시와 같은 방식)
        private static readonly Color ConstructionTint = new Color(0.55f, 0.72f, 1f, 1f);
        private static readonly Color DemolitionTint = new Color(1f, 0.5f, 0.45f, 1f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private MaterialPropertyBlock _phaseBlock;

        /// <summary>필수 시설 중형·대형 공사는 배드엔딩 타이머 유예 (기획서 3장 '개선 기대감')</summary>
        public bool GrantsDefeatGrace => Data != null && Data.category == BuildingType.Essential && Data.sizeType != BuildingSizeType.Small;

        /// <summary>공사 시작 (BuildingManager가 설치할 때, 세이브 복원 때). weeks가 0 이하면 바로 운영</summary>
        public void BeginConstruction(int weeks, int totalWeeks = 0)
        {
            if (weeks <= 0) { SetOperating(); return; }
            Phase = BuildingPhase.UnderConstruction;
            WeeksRemaining = weeks;
            PhaseTotalWeeks = Mathf.Max(weeks, totalWeeks);
            if (GrantsDefeatGrace) InfraTown.Core.GameOutcomeManager.Instance?.RequestDefeatGrace(this);
            ApplyPhaseVisual();
            OnPhaseChanged?.Invoke(this);
        }

        /// <summary>철거 시작 (세이브 복원 때 — 플레이어 철거는 TryDemolish)</summary>
        public void BeginDemolition(int weeks, int totalWeeks = 0)
        {
            if (weeks <= 0) { DestroyBuilding(); return; }
            ReleaseGrace();
            Phase = BuildingPhase.Demolishing;
            WeeksRemaining = weeks;
            PhaseTotalWeeks = Mathf.Max(weeks, totalWeeks);
            ApplyPhaseVisual();
            OnPhaseChanged?.Invoke(this);
        }

        /// <summary>
        /// 한 주 진행 (GameLoopManager 주간 틱). 운영 상태가 바뀌었으면(완공·철거 끝) true — 그때 마을을 다시 계산
        /// </summary>
        public bool AdvanceWeek()
        {
            if (Phase == BuildingPhase.Operating || WeeksRemaining <= 0) return false;
            WeeksRemaining--;
            if (WeeksRemaining > 0) { OnPhaseChanged?.Invoke(this); return false; }

            if (Phase == BuildingPhase.UnderConstruction)
            {
                SetOperating();
                OnConstructionCompleted?.Invoke(this);
            }
            else
            {
                Phase = BuildingPhase.Operating; // 철거 끝 → 사라짐
                DestroyBuilding();
            }
            return true;
        }

        /// <summary>바로 운영 (공사 기간이 0인 건물, 테스트)</summary>
        public void SetOperating()
        {
            bool changed = Phase != BuildingPhase.Operating || WeeksRemaining != 0;
            ReleaseGrace();
            Phase = BuildingPhase.Operating;
            WeeksRemaining = 0;
            PhaseTotalWeeks = 0;
            ApplyPhaseVisual();
            if (changed) OnPhaseChanged?.Invoke(this);
        }

        private void ReleaseGrace() => InfraTown.Core.GameOutcomeManager.Instance?.ReleaseDefeatGrace(this);

        /// <summary>공사 기간 없이 바로 완공된 건물의 완공 알림 (BuildingManager가 설치 직후 부름)</summary>
        internal static void RaiseConstructionCompleted(BuildingInstance building) => OnConstructionCompleted?.Invoke(building);

        // 일괄 철거 모드에서 고른 건물 표시 (사용자 기획 2026-12-03, 공사·철거 색보다 우선)
        private Color? _selectionTint;

        /// <summary>일괄 철거로 골라져 있는지 (BulkDemolitionManager가 표시)</summary>
        public bool IsSelectedForDemolition => _selectionTint != null;

        /// <summary>일괄 철거 선택 표시를 켜고 끔 (색은 머티리얼은 그대로 두고 덮어씌움)</summary>
        public void SetDemolitionSelected(bool selected, Color tint)
        {
            Color? next = selected ? tint : (Color?)null;
            if (next == _selectionTint) return;
            _selectionTint = next;
            ApplyPhaseVisual();
        }

        private void ApplyPhaseVisual()
        {
            if (_phaseBlock == null) _phaseBlock = new MaterialPropertyBlock();
            Color? tint = _selectionTint ?? Phase switch
            {
                BuildingPhase.UnderConstruction => ConstructionTint,
                BuildingPhase.Demolishing => DemolitionTint,
                _ => (Color?)null,
            };
            foreach (var rend in GetComponentsInChildren<Renderer>(true))
            {
                if (tint == null) { rend.SetPropertyBlock(null); continue; }
                var mat = rend.sharedMaterial;
                if (mat == null) continue;
                _phaseBlock.Clear();
                if (mat.HasProperty(BaseColorId)) _phaseBlock.SetColor(BaseColorId, mat.GetColor(BaseColorId) * tint.Value);
                if (mat.HasProperty(ColorId)) _phaseBlock.SetColor(ColorId, mat.GetColor(ColorId) * tint.Value);
                rend.SetPropertyBlock(_phaseBlock);
            }
        }

        /// <summary>테스트용: 지금 공사·철거 색 표시 중인지</summary>
        public bool IsShowingPhaseTint
        {
            get
            {
                var r = GetComponentInChildren<Renderer>(true);
                if (r == null) return false;
                var b = new MaterialPropertyBlock();
                r.GetPropertyBlock(b);
                return !b.isEmpty;
            }
        }


        private void OnMouseDown()
        {
            // 마우스 왼쪽 버튼 클릭 시 UI 호출. UI 위를 누른 클릭은 건물로 넘기지 않음
            if (InfraTown.Core.PointerGuard.IsPointerOverUI()) return;

            // 건설 모드 중에는 건물 정보 창을 띄우지 않음 (설치 클릭이 옆 건물 클릭으로 처리되지 않도록)
            if (BuildingManager.Instance != null && BuildingManager.Instance.IsBuildMode) return;

            // 일괄 철거 모드에서는 클릭이 선택이 됨 (BulkDemolitionManager가 그리드 클릭으로 처리) — 정보창을 띄우지 않음
            if (BulkDemolitionManager.IsActiveNow) return;

            // 배드엔딩(게임 오버) 뒤에는 건물 정보 창(철거 버튼)을 띄우지 않음 (사용자 기획 2026-11-24)
            if (!InfraTown.Core.GameOutcomeManager.CanModifyTownNow) return;

            // 튜토리얼 중에는 철거를 알려 주는 단계에서만 건물 정보 창을 엶 (사용자 기획 2026-11-26)
            if (InfraTown.EventSystem.TutorialDialogues.BlocksBuildingClick)
            {
                string hint = InfraTown.EventSystem.TutorialDialogues.Instance?.CurrentHint();
                if (hint != null) InfraTown.UI.ToastUIManager.Instance?.ShowToast(hint);
                return;
            }

            if (InfraTown.UI.BuildingUIManager.Instance != null)
            {
                InfraTown.UI.BuildingUIManager.Instance.OnBuildingClicked(this);
            }
        }

        //private void OnMouseOver()
        //{
        //    // 우클릭 더블클릭 검출
        //    if (Input.GetMouseButtonDown(1))
        //    {
        //        float timeSinceLastClick = Time.time - _lastRightClickTime;

        //        if (timeSinceLastClick <= DoubleClickThreshold)
        //        {
        //            DestroyBuilding();
        //        }

        //        _lastRightClickTime = Time.time;
        //    }
        //}

        /// <summary>지금 철거할 수 있는지 (배드엔딩 게임 오버면 false, 세이브 복원 중은 항상 true) — UI가 [철거] 버튼을 끄는 데 쓴다</summary>
        public static bool CanDemolishNow => InfraTown.Core.GameOutcomeManager.CanModifyTownNow || InfraTown.Save.SaveSystem.IsApplying;

        /// <summary>
        /// UI [철거] 버튼용 (사용자 2026-11-25): 철거할 수 있으면 철거하고 true, 게임 오버면 아무것도 하지 않고 false.
        /// Destroy(gameObject)를 직접 부르면 게임 오버 뒤에도 철거되므로 이것을 쓴다
        /// </summary>
        public bool TryDemolish()
        {
            if (!CanDemolishNow) return false;
            if (IsDemolishing) return true; // 이미 철거 중

            // 공사 중이면 즉시 취소, 환불 없음 (사용자 결정 2026-12-03)
            if (IsUnderConstruction) { DestroyBuilding(); return true; }

            // 철거 기간 (사용자 기획 2026-12-03, 기획서 3장 — 소형 1·중형 2·대형 3주, 인프라·튜토리얼 중은 즉시)
            int weeks = BuildingManager.Instance != null ? BuildingManager.Instance.GetDemolitionWeeks(Data) : 0;
            if (weeks <= 0) { DestroyBuilding(); return true; }

            // 철거를 시작하면 바로 기능 정지 (수용 인구·전기·시설 효과·유지비), 칸은 끝날 때까지 차지 (사용자 결정 2026-12-03)
            BeginDemolition(weeks);
            InfraTown.Core.GameLoopManager.Instance?.RecalculateAll();
            BuildingManager.Instance?.NotifyDemolitionStarted(this);
            return true;
        }

        /// <summary>
        /// 철거. 배드엔딩(게임 오버) 뒤에는 철거하지 않는다 (사용자 기획 2026-11-24, GameOutcomeManager.CanModifyTown).
        /// 세이브 복원 중(SaveSystem.IsApplying)에는 씬에 있던 건물을 바꾸기 위해 항상 철거
        /// </summary>
        public void DestroyBuilding()
        {
            if (!CanDemolishNow)
            {
                Debug.LogWarning($"[BuildingInstance] 게임이 끝나 '{(Data != null ? Data.buildingName : name)}'을(를) 철거할 수 없습니다.");
                return;
            }
            NotifyDestroyed();
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject); // 에디터 테스트
        }

        // ─── 철거 알림 보장 ───
        // UI 등에서 Destroy(gameObject)를 직접 불러도 점유 칸·인구·접근성·유지비가 갱신되도록
        // OnDestroy에서도 한 번만 알린다. 씬 전환/게임 종료로 사라지는 경우는 알리지 않는다.

        private bool _destroyNotified;
        private static bool _applicationQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQuitFlag()
        {
            _applicationQuitting = false;
            Application.quitting -= OnApplicationQuitting;
            Application.quitting += OnApplicationQuitting;
        }

        private static void OnApplicationQuitting() => _applicationQuitting = true;

        private void OnDestroy()
        {
            if (_applicationQuitting || !gameObject.scene.isLoaded) return;
            NotifyDestroyed();
        }

        private void NotifyDestroyed()
        {
            if (_destroyNotified || Data == null) return;
            _destroyNotified = true;
            ReleaseGrace(); // 공사 중에 사라져도 배드엔딩 유예가 남지 않게
            OnBuildingDestroyed?.Invoke(this);
        }
    }
}