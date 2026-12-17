using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scripts.UI.SubItem
{
    /*
     * File: UI_LootContainerPanel.cs
     * Desc : 전리품 컨테이너 패널 UI 
     */
    public class UI_LootContainerPanel : UI_Base
    {
        [Header("UI Components")]
        [SerializeField] TextMeshProUGUI _titleText;
        [SerializeField] UI_GridContainer _internalGrid;

        [Header("Auto Search")]
        [Tooltip("켜면 컨테이너를 여는 즉시 검색 버튼을 누른 것처럼 수색이 자동으로 시작된다. (수색 시간/스피너/취소 버튼은 그대로)")]
        [SerializeField] bool _autoSearchOnOpen = true;

        [Header("Unsearched Overlay")]
        [SerializeField] GameObject _unsearchedOverlay;
        [SerializeField] Button _searchButton; // 덮개를 클릭해서 수색을 시작할 버튼
        [SerializeField] Image _searchProgressBar; // 수색 진행도 (optional)

        [Header("Unsearched Overlay - Spinner / Cancel / Timer")]
        [SerializeField] RectTransform _spinnerIcon;      // "미확인" 옆 회전 로딩 아이콘 
        [SerializeField] Button _cancelSearchButton;      // 수색 취소(빨간 X) 버튼. 수색 중에만 표시
        [SerializeField] TextMeshProUGUI _remainingTimeText; // "0:04" 형식 남은 시간 표시
        [SerializeField] float _spinnerDegreesPerSecond = 180f;

        LootContainer _lootData;
        Action<UI_LootContainerPanel> _onSearchComplete;
        Coroutine _searchCoroutine;
        bool _isSearched = false;

        UI_GridItem _lockedContainerItem;
        readonly List<ItemData> _unplaced = new List<ItemData>(); // 그리드 공간 부족으로 못 놓은 아이템 (닫을 때 보존)

        public override bool Init()
        {
            if (base.Init() == false) return false;

            if (_searchButton != null)
                _searchButton.onClick.AddListener(OnClickSearch);

            if (_cancelSearchButton != null)
                _cancelSearchButton.onClick.AddListener(OnClickCancelSearch);

            return true;
        }

        public void Setup(LootContainer lootData, Action<UI_LootContainerPanel> onSearchComplete = null)
        {
            Init(); // UI_Base 초기화 보장

            _lootData = lootData;
            _onSearchComplete = onSearchComplete;
            _isSearched = false;
            _unplaced.Clear();

            // 이전 컨테이너로 실행 중이던 수색 코루틴이 있다면 정리
            if (_searchCoroutine != null)
            {
                StopCoroutine(_searchCoroutine);
                _searchCoroutine = null;
            }

            // 타이틀과 아이콘 세팅
            if (_titleText != null)
                _titleText.text = Loc.Get(lootData.SourceArmor != null ? lootData.SourceArmor.itemName : lootData.Name);

            // 내부 그리드 리사이징 (수색 완료 전엔 안 보일 수 있으나 미리 세팅)
            if (_internalGrid != null)
            {
                _internalGrid.ClearAllSilently();   // 재사용 시 이전 아이템 뷰 정리 (전역 이벤트 없이)
                _internalGrid.transform.DestroyAllChildren();
                _internalGrid.SetCellSize(LootCellSize, _internalGrid.CellSpacing);   // 프리팹 값(64)이 플레이어 그리드(128)보다 작아 상자 칸이 절반으로 보였다
                _internalGrid.Resize(lootData.Cols, lootData.Rows);
                _internalGrid.SetLootSource(true);  // 이 그리드에서 나가는 아이템에 FIR 부여
                FitGridLayout();
                _lockedContainerItem = null;

                // 컨테이너 자신(조끼/배낭 등)을 (0,0)에 자기 그리드 크기만큼 차지하는
                // "잠긴" 아이템으로 배치. 실제 아이템(_lootData.Items)은 아래에서
                // 그 다음 빈 칸부터 채워지므로 서로 겹치지 않는다.
                if (lootData.SourceArmor != null)
                {
                    if (_internalGrid.AddItem(lootData.SourceArmor, 0, 0))
                    {
                        _lockedContainerItem = _internalGrid.FindGridItem(lootData.SourceArmor);
                        if (_lockedContainerItem != null)
                            _lockedContainerItem.IsLocked = true;
                    }
                    else
                    {
                        Debug.LogWarning($"[UI_LootContainerPanel] '{lootData.Name}': 컨테이너 자신({lootData.SourceArmor.itemName})을 " +
                                          $"그리드({lootData.Cols}x{lootData.Rows})에 배치하지 못했습니다. GridWidth/GridHeight가 그리드 크기를 초과하지 않는지 확인하세요.");
                    }
                }

                // BuildGrid()/Resize()가 LayoutElement.preferredHeight를 갱신하고
                // LayoutRebuilder.MarkLayoutForRebuild를 호출하지만, 그 리빌드는
                // 다음 레이아웃 패스(주로 다음 프레임)에 실제로 적용된다. 그리드를
                // 비활성화하기 전에 강제로 즉시 리빌드해서, 바로 이어지는
                // SyncOverlayToGrid()가 최신(정확한) InternalGrid 크기를 읽도록 한다.
                LayoutRebuilder.ForceRebuildLayoutImmediate(_internalGrid.GetComponent<RectTransform>());

                _internalGrid.gameObject.SetActive(false); // 수색 전 숨김
            }

            // 미확인 덮개를 InternalGrid와 정확히 같은 위치/크기로 맞춘다.
            // (프리팹에서 UnsearchedOverlay에 고정 anchoredPosition/sizeDelta를 넣어두면
            // Header 높이나 그리드 행/열 수가 바뀔 때마다 어긋나므로, 매 Setup()마다
            // InternalGrid 기준으로 동기화한다.)
            SyncOverlayToGrid();

            // 미확인 덮개 활성화
            if (_unsearchedOverlay != null)
                _unsearchedOverlay.SetActive(true);

            // 대기 상태 UI 초기화: 스피너/취소버튼/타이머는 수색이 "진행 중"일 때만 보이므로
            // Setup 직후(=아직 수색 시작 전)에는 꺼둔다.
            ResetSearchStateUI();

            // SearchButton은 이제 UnsearchedOverlay가 아니라 Header에 상시 배치되어 있으므로
            // 타이틀 옆 "확인" 버튼, 오버레이 On/Off와 별개로 여기서 직접 켜줘야 한다.
            // 재사용 시(Setup 재호출) 이전 컨테이너가 이미 수색 완료 상태였다면
            // 버튼이 꺼져있을 수 있으므로 항상 초기 상태로 리셋.
            if (_searchButton != null)
            {
                _searchButton.gameObject.SetActive(true);
                _searchButton.interactable = true;
            }

            if (_searchProgressBar != null)
                _searchProgressBar.fillAmount = 0f;

            // 처음 여는 컨테이너는 자동 수색이 켜져 있으면 검색 버튼을 누른 것과 같은 경로(OnClickSearch)로 수색을 시작한다.
            // 수색 시간(스탯 반영), 스피너, 취소 버튼이 그대로 동작하고, 경험치 콜백은 수색이 끝날 때 첫 1회만 호출된다.
            if (lootData.IsSearched)
                CompleteSearch(false);
            else if (_autoSearchOnOpen && gameObject.activeInHierarchy)
                OnClickSearch();
        }

        // GridArea에는 레이아웃 요소가 없어 높이가 0으로 접히므로, 그리드 크기를 LayoutElement로 알려준다.
        // 그리드는 좌상단 기준으로 고정(타르코프처럼 왼쪽 정렬).
        // 플레이어 소지 그리드(PocketContentRow 등)와 같은 칸 크기
        const float LootCellSize = 128f;

        void FitGridLayout()
        {
            RectTransform gridRt = _internalGrid.GetComponent<RectTransform>();
            gridRt.anchorMin = gridRt.anchorMax = new Vector2(0f, 1f);
            gridRt.pivot = new Vector2(0f, 1f);
            gridRt.anchoredPosition = Vector2.zero;

            if (gridRt.parent is RectTransform area && area != transform)
            {
                LayoutElement le = area.GetComponent<LayoutElement>();
                if (le == null) le = area.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = gridRt.sizeDelta.x;
                le.preferredHeight = gridRt.sizeDelta.y;
            }

        }

        // 수색 시작 전(대기) 상태로 스피너/취소버튼/타이머 텍스트를 되돌린다.
        void ResetSearchStateUI()
        {
            if (_spinnerIcon != null)
            {
                _spinnerIcon.gameObject.SetActive(false);
                _spinnerIcon.localRotation = Quaternion.identity;
            }

            if (_cancelSearchButton != null)
                _cancelSearchButton.gameObject.SetActive(false);

            if (_remainingTimeText != null)
                _remainingTimeText.gameObject.SetActive(false);
        }

        // UnsearchedOverlay의 RectTransform을 InternalGrid와 동일한 anchor/오프셋으로 맞춘다.
        // 프리팹에 넣어둔 고정값(anchoredPosition, sizeDelta)에 의존하지 않게 되어,
        // Header 높이/그리드 행렬 수가 달라져도 항상 InternalGrid를 정확히 덮는다.
        void SyncOverlayToGrid()
        {
            if (_unsearchedOverlay == null || _internalGrid == null) return;

            RectTransform overlayRt = _unsearchedOverlay.GetComponent<RectTransform>();
            RectTransform gridRt = _internalGrid.GetComponent<RectTransform>();
            if (overlayRt == null || gridRt == null) return;

            overlayRt.anchorMin = gridRt.anchorMin;
            overlayRt.anchorMax = gridRt.anchorMax;
            overlayRt.pivot = gridRt.pivot;
            overlayRt.anchoredPosition = gridRt.anchoredPosition;
            overlayRt.sizeDelta = gridRt.sizeDelta;
        }

        void OnClickSearch()
        {
            if (_isSearched || _searchCoroutine != null) return;

            // 실제 수색 시간은 스탯(SearchSpeedMultiplier)에 영향받음
            float actualDuration = _lootData.SearchDuration / Managers.Game.Stats.SearchSpeedMultiplier;
            _searchCoroutine = StartCoroutine(SearchRoutine(actualDuration));
        }

        /// <summary>
        ///  수색 진행 중 클릭하면 취소하고 대기 상태(수색 버튼 다시 표시)로 되돌린다.
        /// </summary>
        void OnClickCancelSearch()
        {
            if (_searchCoroutine == null) return;

            StopCoroutine(_searchCoroutine);
            _searchCoroutine = null;

            if (_searchProgressBar != null)
                _searchProgressBar.fillAmount = 0f;

            ResetSearchStateUI();

            if (_searchButton != null)
            {
                _searchButton.gameObject.SetActive(true);
                _searchButton.interactable = true;
            }
        }

        IEnumerator SearchRoutine(float duration)
        {
            // 수색 버튼을 숨기고 진행 중 UI(스피너/취소버튼/타이머)를 노출
            if (_searchButton != null)
            {
                _searchButton.gameObject.SetActive(false);
            }

            if (_spinnerIcon != null)
                _spinnerIcon.gameObject.SetActive(true);

            if (_cancelSearchButton != null)
                _cancelSearchButton.gameObject.SetActive(true);

            if (_remainingTimeText != null)
                _remainingTimeText.gameObject.SetActive(true);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;

                if (_searchProgressBar != null)
                {
                    _searchProgressBar.fillAmount = elapsed / duration;
                }

                // 스피너 회전
                if (_spinnerIcon != null)
                {
                    _spinnerIcon.Rotate(0f, 0f, -_spinnerDegreesPerSecond * Time.deltaTime);
                }

                // 남은 시간 "0:04" 형식 갱신.
                if (_remainingTimeText != null)
                {
                    float remaining = Mathf.Max(0f, duration - elapsed);
                    int totalSeconds = Mathf.CeilToInt(remaining);
                    int minutes = totalSeconds / 60;
                    int seconds = totalSeconds % 60;
                    _remainingTimeText.text = $"{minutes}:{seconds:00}";
                }

                yield return null;
            }

            CompleteSearch(true);
        }

        // 수색 완료 처리. notify == false면(이미 수색한 컨테이너를 다시 열 때) 경험치 콜백을 호출하지 않는다.
        void CompleteSearch(bool notify)
        {
            _isSearched = true;
            if (_lootData != null) _lootData.IsSearched = true;

            if (_unsearchedOverlay != null) _unsearchedOverlay.SetActive(false);
            if (_internalGrid != null) _internalGrid.gameObject.SetActive(true);
            if (_searchButton != null) _searchButton.gameObject.SetActive(false);

            ResetSearchStateUI();

            _unplaced.Clear();
            if (_internalGrid != null && _lootData != null && _lootData.Items != null)
            {
                foreach (var item in new List<ItemData>(_lootData.Items))
                {
                    if (!_internalGrid.TryAdd(item))
                        _unplaced.Add(item);
                }
            }

            _searchCoroutine = null;

            if (notify) _onSearchComplete?.Invoke(this);
        }

        public UI_GridContainer InternalGrid => _internalGrid;
        public bool IsSearched => _isSearched;

        /// <summary>
        /// 그리드에 남은 아이템을 LootContainer.Items에 다시 반영한다. (다시 열었을 때 같은 상태 유지)
        /// </summary>
        public void SyncItemsToData()
        {
            if (_lootData == null || _lootData.Items == null || !_isSearched) return;

            var kept = new List<ItemData>();
            if (_internalGrid != null)
            {
                foreach (UI_GridItem gi in _internalGrid.GetPlacedItems())
                {
                    if (gi == null || gi.IsLocked || gi.Item == null) continue;
                    kept.Add(gi.Item);
                }
            }
            kept.AddRange(_unplaced);

            _lootData.Items.Clear();
            _lootData.Items.AddRange(kept);
        }

        /// <summary>
        /// 루팅 창을 닫을 때: 내용물 저장 -> 그리드 비우기 -> 풀로 반환.
        /// </summary>
        public void Release()
        {
            if (_searchCoroutine != null)
            {
                StopCoroutine(_searchCoroutine);
                _searchCoroutine = null;
            }

            SyncItemsToData();
            if (_internalGrid != null) _internalGrid.ClearAllSilently();

            _lootData = null;
            _onSearchComplete = null;
            Managers.Resource.Destroy(gameObject);
        }

        // 수색 성공 시 경험치를 위해 원본 컨테이너 정보를 리턴
        public LootContainer Data => _lootData;
    }
}