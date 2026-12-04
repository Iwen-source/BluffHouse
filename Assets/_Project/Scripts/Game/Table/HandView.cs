#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using BluffHouse.Game.Audio;
using BluffHouse.Game.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BluffHouse.Game.Table
{
    /// <summary>第一人称 3D 扇形手牌与桌面弃牌堆管理器（间距 0.085m，扇角 -12°..+12°，悬停上浮 12mm）。</summary>
    public sealed class HandView : MonoBehaviour
    {
        /// <summary>HandAnchor 相对 CameraRig 的默认局部位置（确保 5 张牌 20 角点全部高于底部 12% 安全区）。</summary>
        public static readonly Vector3 DefaultHandAnchorLocalPos = new Vector3(-0.035f, -0.140f, 0.56f);
        /// <summary>HandAnchor 相对 CameraRig 的默认局部欧拉角。</summary>
        public static readonly Vector3 DefaultHandAnchorLocalEuler = new Vector3(10f, 0f, 0f);
        /// <summary>手牌横向间距（米）。</summary>
        public const float CardSpacing = 0.085f;
        /// <summary>扇形半张角（度，-12°..+12°）。</summary>
        public const float FanHalfAngle = 12f;
        /// <summary>悬停上浮高度（12mm）。</summary>
        public const float HoverLiftMeters = 0.012f;
        /// <summary>选中额外上浮高度（24mm）。</summary>
        public const float SelectedLiftMeters = 0.024f;
        /// <summary>选牌动画时长（0.12s）。</summary>
        public const float SelectAnimDuration = 0.12f;

        [SerializeField] private Transform? _handAnchor;
        [SerializeField] private Transform? _deckOrigin;
        [SerializeField] private Transform? _tablePileAnchor;
        [SerializeField] private Material? _sharedCardMaterial;

        private readonly List<CardView> _handCards = new List<CardView>(5);
        private readonly List<CardView> _tableCards = new List<CardView>(16);
        private readonly HashSet<int> _selectedCardIds = new HashSet<int>();

        private int _hoveredCardId = -1;
        private bool _interactionLocked;
        private CameraRig? _cameraRig;

        /// <summary>当前已选中的牌 Id 只读集合。</summary>
        public IReadOnlyCollection<int> SelectedCardIds => _selectedCardIds;

        /// <summary>当前手牌锚点 Transform。</summary>
        public Transform? HandAnchor => _handAnchor;

        /// <summary>当前 3D 手牌视图只读列表。</summary>
        public IReadOnlyList<CardView> HandCards => _handCards;

        /// <summary>绑定本机相机基准，使发牌、落桌与摊牌揭示方位均相对本机视角计算。</summary>
        public void SetCameraBasis(CameraRig? cameraRig) => _cameraRig = cameraRig;

        private void Awake()
        {
            ApplyDefaultHandAnchorPose();
        }

        /// <summary>将手牌锚点校准至安全区默认局部位置与倾角。</summary>
        public void ApplyDefaultHandAnchorPose()
        {
            if (_handAnchor == null) return;
            _handAnchor.localPosition = DefaultHandAnchorLocalPos;
            _handAnchor.localRotation = Quaternion.Euler(DefaultHandAnchorLocalEuler);
        }

        /// <summary>选中集合变更通知事件。</summary>
        public event Action? OnSelectionChanged;

        /// <summary>显式配置锚点与共享图集材质（供场景构建器与测试使用）。</summary>
        public void Configure(Transform handAnchor, Transform deckOrigin, Transform tablePileAnchor, Material sharedCardMaterial)
        {
            _handAnchor = handAnchor;
            _deckOrigin = deckOrigin;
            _tablePileAnchor = tablePileAnchor;
            _sharedCardMaterial = sharedCardMaterial;
        }

        /// <summary>锁定或解锁 3D 手牌点击/悬停交互（动画演出期间锁输入）。</summary>
        public void SetInteractionLocked(bool locked) => _interactionLocked = locked;

        /// <summary>清空当前选中手牌并复位高度。</summary>
        public void ClearSelection()
        {
            if (_selectedCardIds.Count == 0) return;
            _selectedCardIds.Clear();
            RelayoutHand(SelectAnimDuration);
            OnSelectionChanged?.Invoke();
        }

        /// <summary>切换指定牌 Id 的选中状态（最多选 3 张，选牌动画 0.12s）。</summary>
        public void ToggleCardSelection(int cardId)
        {
            if (_interactionLocked) return;
            if (_selectedCardIds.Contains(cardId))
            {
                _selectedCardIds.Remove(cardId);
            }
            else if (_selectedCardIds.Count < 3)
            {
                _selectedCardIds.Add(cardId);
            }

            AudioDirector.Active?.PlayUi(SfxId.CardSelect);
            RelayoutHand(SelectAnimDuration);
            OnSelectionChanged?.Invoke();
        }

        /// <summary>立即按最新手牌同步 3D 手牌对象（支持断线重连快照重建）。</summary>
        public void SyncHandImmediate(IReadOnlyList<int> cardIds)
        {
            ClearList(_handCards);
            _selectedCardIds.Clear();
            _hoveredCardId = -1;
            if (_handAnchor == null || cardIds == null) return;

            for (int i = 0; i < cardIds.Count; i++)
            {
                CardView card = SpawnCardObject("HandCard_" + i, _handAnchor, interactive: true);
                card.Bind(cardIds[i], showFace: true);
                _handCards.Add(card);
            }

            RelayoutHand(0f);
            OnSelectionChanged?.Invoke();
        }

        /// <summary>播放发牌动画：每张 0.45s、间隔 0.08s 从牌堆飞向扇形手牌位。</summary>
        public IEnumerator CoDealHand(IReadOnlyList<int> cardIds, float perCardDuration = 0.45f, float stagger = 0.08f)
        {
            ClearList(_handCards);
            _selectedCardIds.Clear();
            _hoveredCardId = -1;
            if (_handAnchor == null || cardIds == null) yield break;

            int count = cardIds.Count;
            Vector3 spawnWorld = _deckOrigin != null ? _deckOrigin.position : Vector3.up * 0.78f;
            Quaternion basisRot = GetCameraBasisRotation();
            for (int i = 0; i < count; i++)
            {
                CardView card = SpawnCardObject("HandCard_" + i, _handAnchor, interactive: true);
                card.Bind(cardIds[i], showFace: true);
                card.transform.position = spawnWorld;
                card.transform.rotation = basisRot * CardView.TableFaceDownRotation;
                _handCards.Add(card);

                ComputeFanPose(i, count, false, false, out Vector3 targetLocalPos, out Quaternion targetLocalRot);
                AudioDirector.Active?.Play(SfxId.Deal, spawnWorld);
                card.AnimateLocalTo(targetLocalPos, targetLocalRot, perCardDuration);
                if (stagger > 0f && i < count - 1) yield return new WaitForSeconds(stagger);
            }

            yield return new WaitForSeconds(Mathf.Min(perCardDuration, 0.35f));
            OnSelectionChanged?.Invoke();
        }

        /// <summary>播放出牌动画（0.35s）：从指定座位起点飞向桌面中心，背面朝上堆叠。</summary>
        public IEnumerator CoPlayCardsToTable(Vector3 sourceWorldPos, int count, float duration = 0.35f)
        {
            if (_tablePileAnchor == null || count <= 0) yield break;
            int clamped = Mathf.Clamp(count, 1, 3);
            Quaternion basisRot = GetCameraBasisRotation();
            Vector3 basisRight = _cameraRig != null ? _cameraRig.LocalRight : _tablePileAnchor.right;
            Vector3 basisForward = _cameraRig != null ? _cameraRig.LocalForward : _tablePileAnchor.forward;
            for (int i = 0; i < clamped; i++)
            {
                CardView card = SpawnCardObject("TableCard_" + _tableCards.Count, _tablePileAnchor, interactive: false);
                card.Bind(-1, showFace: false);
                card.transform.position = sourceWorldPos;
                card.transform.rotation = basisRot * CardView.TableFaceDownRotation;
                _tableCards.Add(card);

                float stackY = _tableCards.Count * 0.0022f;
                float jitterX = ((_tableCards.Count % 3) - 1) * 0.022f;
                float jitterZ = (((_tableCards.Count + 1) % 3) - 1) * 0.016f;
                float yaw = ((_tableCards.Count * 37) % 50) - 25f;
                Vector3 dstWorld = _tablePileAnchor.position + (basisRight * jitterX) + (Vector3.up * stackY) + (basisForward * jitterZ);
                Quaternion dstRot = basisRot * Quaternion.Euler(0f, yaw, 0f) * CardView.TableFaceDownRotation;
                card.AnimateWorldArcTo(dstWorld, dstRot, duration, 0.14f);
            }

            yield return new WaitForSeconds(duration);
            AudioDirector.Active?.Play(SfxId.CardPlay, _tablePileAnchor.position);
        }

        /// <summary>质疑摊牌：逐张将桌面最新牌翻开（0.35s/张）。</summary>
        public IEnumerator CoRevealCards(IReadOnlyList<int> revealedCardIds, float perCardDuration = 0.35f)
        {
            if (_tablePileAnchor == null || revealedCardIds == null || revealedCardIds.Count == 0) yield break;
            Quaternion basisRot = GetCameraBasisRotation();
            Vector3 basisRight = _cameraRig != null ? _cameraRig.LocalRight : _tablePileAnchor.right;
            Vector3 basisForward = _cameraRig != null ? _cameraRig.LocalForward : _tablePileAnchor.forward;
            int n = revealedCardIds.Count;
            for (int i = 0; i < n; i++)
            {
                CardView card;
                int reuseIndex = _tableCards.Count - n + i;
                if (reuseIndex >= 0 && reuseIndex < _tableCards.Count)
                {
                    card = _tableCards[reuseIndex];
                }
                else
                {
                    card = SpawnCardObject("RevealCard_" + i, _tablePileAnchor, interactive: false);
                    _tableCards.Add(card);
                }

                float offsetX = (i - ((n - 1) * 0.5f)) * 0.095f;
                card.transform.position = _tablePileAnchor.position + (basisRight * offsetX) + (Vector3.up * 0.025f) + (basisForward * 0.05f);
                card.transform.rotation = basisRot * CardView.TableFaceDownRotation;
                AudioDirector.Active?.Play(SfxId.CardFlip, card.transform.position);
                yield return card.AnimateFlipToFace(revealedCardIds[i], perCardDuration);
            }
        }

        private Quaternion GetCameraBasisRotation()
        {
            if (_cameraRig != null) return _cameraRig.BaseRotation;
            return _tablePileAnchor != null ? _tablePileAnchor.rotation : Quaternion.identity;
        }

        /// <summary>清空桌面牌堆（轮次重置时调用）。</summary>
        public void ClearTablePile() => ClearList(_tableCards);

        /// <summary>处理一次指针点击射线（若指针位于 UI 上则拦截不选牌，供运行时与测试共用）。</summary>
        public bool TryProcessPointerClick(Ray ray, bool pointerOverUi)
        {
            if (_interactionLocked || _handCards.Count == 0 || pointerOverUi) return false;
            int hitCardId = RaycastHandCardId(ray);
            if (hitCardId < 0) return false;
            ToggleCardSelection(hitCardId);
            return true;
        }

        private void Update()
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                if (_hoveredCardId >= 0)
                {
                    _hoveredCardId = -1;
                    RelayoutHand(SelectAnimDuration);
                }

                return;
            }

            if (_interactionLocked || _handCards.Count == 0) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ClearSelection();
                return;
            }

            Camera? cam = _cameraRig != null && _cameraRig.MainCamera != null ? _cameraRig.MainCamera : Camera.main;
            if (cam == null) return;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            int hitCardId = RaycastHandCardId(ray);

            if (hitCardId != _hoveredCardId)
            {
                _hoveredCardId = hitCardId;
                if (_hoveredCardId >= 0) AudioDirector.Active?.PlayUi(SfxId.CardHover);
                RelayoutHand(SelectAnimDuration);
            }

            if (hitCardId >= 0 && Input.GetMouseButtonDown(0))
            {
                ToggleCardSelection(hitCardId);
            }
        }

        private int RaycastHandCardId(Ray ray)
        {
            RaycastHit[] hits = Physics.RaycastAll(ray, 3.5f);
            float bestDist = float.MaxValue;
            int bestId = -1;
            for (int i = 0; i < hits.Length; i++)
            {
                CardView? view = hits[i].collider.GetComponentInParent<CardView>();
                if (view != null && _handCards.Contains(view) && hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    bestId = view.CardId;
                }
            }

            return bestId;
        }

        private void RelayoutHand(float duration)
        {
            int count = _handCards.Count;
            for (int i = 0; i < count; i++)
            {
                CardView card = _handCards[i];
                bool selected = _selectedCardIds.Contains(card.CardId);
                bool hovered = card.CardId == _hoveredCardId;
                ComputeFanPose(i, count, hovered, selected, out Vector3 pos, out Quaternion rot);
                card.AnimateLocalTo(pos, rot, duration);
            }
        }

        private static void ComputeFanPose(int index, int count, bool hovered, bool selected, out Vector3 localPos, out Quaternion localRot)
        {
            float center = (count - 1) * 0.5f;
            float offset = index - center;
            float norm = count > 1 ? offset / center : 0f;
            float x = offset * CardSpacing;
            float arcY = -(norm * norm) * 0.014f;
            float lift = (hovered ? HoverLiftMeters : 0f) + (selected ? SelectedLiftMeters : 0f);
            float z = (index * -0.0025f) + (selected ? -0.015f : 0f);
            float rollZ = -norm * FanHalfAngle;
            float tiltX = selected ? -10f : (hovered ? -5f : 0f);

            localPos = new Vector3(x, arcY + lift, z);
            localRot = Quaternion.Euler(tiltX, 0f, rollZ);
        }

        private CardView SpawnCardObject(string cardName, Transform parent, bool interactive)
        {
            GameObject go = new GameObject(cardName);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;
            if (interactive)
            {
                BoxCollider col = go.AddComponent<BoxCollider>();
                col.size = new Vector3(CardView.CardWidth, CardView.CardHeight, CardView.CardThickness);
            }

            float halfThick = CardView.CardThickness * 0.5f;
            MeshRenderer frontMr = CreateCardFaceQuad("FrontQuad", go.transform, new Vector3(0f, 0f, -halfThick), Quaternion.identity);
            MeshRenderer backMr = CreateCardFaceQuad("BackQuad", go.transform, new Vector3(0f, 0f, halfThick), Quaternion.Euler(0f, 180f, 0f));

            CardView view = go.AddComponent<CardView>();
            view.Configure(frontMr, _sharedCardMaterial!, backMr);
            return view;
        }

        private static MeshRenderer CreateCardFaceQuad(string quadName, Transform parent, Vector3 localPos, Quaternion localRot)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = quadName;
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = localRot;
            quad.transform.localScale = new Vector3(CardView.CardWidth, CardView.CardHeight, 1f);
            Collider? quadCol = quad.GetComponent<Collider>();
            if (quadCol != null) Destroy(quadCol);

            MeshRenderer mr = quad.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return mr;
        }

        private static void ClearList(List<CardView> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null) Destroy(list[i].gameObject);
            }

            list.Clear();
        }
    }
}
