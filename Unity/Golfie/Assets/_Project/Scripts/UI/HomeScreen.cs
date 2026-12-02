using System;
using _Project.Scripts.Services;
using _Project.Scripts.Services.Save;
using LitMotion;
using LitMotion.Extensions;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// The home screen's flow. Showing it opens an iris on the next hole and slides the bars in.
    /// Choosing a level shoots a ball from the previous hole into the chosen one, closes the iris on it
    /// and raises levelChosen with the level's 0-based index.
    /// </summary>
    public sealed class HomeScreen : MonoBehaviour
    {
        private static readonly int IrisCenter = Shader.PropertyToID("_Center");
        private static readonly int IrisRadius = Shader.PropertyToID("_Radius");

        [Header("Map")]
        [SerializeField] private ScrollRect map;
        [Tooltip("In play order, as children of the map's content, which is anchored to the bottom of the viewport.")]
        [SerializeField] private LevelNode[] levels = Array.Empty<LevelNode>();
        [Tooltip("Where the ball is shot from for the first level.")]
        [SerializeField] private RectTransform tee;
        [Tooltip("Ball and shadow are children of the map's content, drawn after the holes.")]
        [SerializeField] private RectTransform ball;
        [SerializeField] private RectTransform ballShadow;
        [Tooltip("Where the map puts the hole in play, as a fraction of the viewport's height from the bottom.")]
        [SerializeField, Range(0f, 1f)] private float focusHeight = 0.42f;

        [Header("Screen")]
        [SerializeField] private RectTransform topBar;
        [SerializeField] private RectTransform bottomBar;
        [Tooltip("Full-screen Golfie/UI/Iris image. While enabled it also blocks input.")]
        [SerializeField] private Image iris;
        [SerializeField] private TMP_Text playLabel;
        [SerializeField] private UnityEvent<int> levelChosen;

        private Material _iris;
        private Vector2 _topRest, _bottomRest;
        private int _next;

        private void Awake()
        {
            _iris = new Material(iris.material); // animated, so the shared asset stays untouched
            iris.material = _iris;
            _topRest = topBar.anchoredPosition;
            _bottomRest = bottomBar.anchoredPosition;
        }

        private void OnEnable() => Show();

        private void OnDestroy() => Destroy(_iris);

        /// <summary>Refreshes the map from the save, opens the iris on the next hole and slides the bars in.</summary>
        public async void Show()
        {
            try
            {
                SetIris(true, 0f);
                ball.gameObject.SetActive(false);
                ballShadow.gameObject.SetActive(false);
                await Awaitable.NextFrameAsync(destroyCancellationToken); // let the canvas take the screen's size
                await RefreshAsync();

                RectTransform hole = levels[_next].Hole;
                map.StopMovement();
                map.content.anchoredPosition = new Vector2(map.content.anchoredPosition.x, ScrollTarget(ContentPoint(hole)));
                _iris.SetVector(IrisCenter, IrisPoint(hole));

                SlideBars(true, 0.6f);
                await Play(LMotion.Create(0f, IrisCoverRadius(), 0.9f).WithEase(Ease.InCubic).BindToMaterialFloat(_iris, IrisRadius));
                SetIris(false, 0f);
            }
            catch (OperationCanceledException) { }
        }

        /// <summary>For the play button: the first level not won yet, or the last one once all are won.</summary>
        public void PlayNext() => PlayLevel(_next);

        public async void PlayLevel(int index)
        {
            if (index < 0 || index >= levels.Length)
            {
                Debug.LogError($"{name}: there is no level {index}; the map has {levels.Length}.", this);
                return;
            }

            try
            {
                SetIris(true, 1e5f); // still see-through, but blocks taps while the shot plays
                map.StopMovement();
                RectTransform target = levels[index].Hole;
                Vector2 from = ContentPoint(index > 0 ? levels[index - 1].Hole : tee);
                Vector2 to = ContentPoint(target);

                SlideBars(false, 0.35f);
                await Play(LMotion.Create(map.content.anchoredPosition.y, ScrollTarget((from + to) * 0.5f), 0.45f)
                    .WithEase(Ease.InOutCubic).BindToAnchoredPositionY(map.content));
                await ShootBall(from, to);
                _ = LMotion.Punch.Create(Vector3.one, Vector3.one * 0.4f, 0.45f).BindToLocalScale(target).AddTo(this); // plays while the iris closes

                _iris.SetVector(IrisCenter, IrisPoint(target));
                await Play(LMotion.Create(IrisCoverRadius(), 0f, 0.65f).WithEase(Ease.InCubic).BindToMaterialFloat(_iris, IrisRadius));
                levelChosen.Invoke(index);
            }
            catch (OperationCanceledException) { }
        }

        private async Awaitable RefreshAsync()
        {
            ISaveService save = ServiceProvider.Save;
            var won = new bool[levels.Length];
            for (int i = 0; i < levels.Length; i++)
                won[i] = await save.LoadAsync(SaveKeys.LevelStars(i)) > 0;
            destroyCancellationToken.ThrowIfCancellationRequested();

            _next = Array.IndexOf(won, false);
            if (_next < 0)
                _next = levels.Length - 1;
            for (int i = 0; i < levels.Length; i++)
                levels[i].Show(won[i], i == _next);
            playLabel.text = $"Hole {_next + 1}";
        }

        private async Awaitable ShootBall(Vector2 from, Vector2 to)
        {
            float distance = Vector2.Distance(from, to);
            float height = Mathf.Clamp(distance * 0.5f, 140f, 420f);
            ball.gameObject.SetActive(true);
            ballShadow.gameObject.SetActive(true);

            // Seen from above: the shadow keeps to the ground while the ball rises, grows and comes down.
            await Play(LMotion.Create(0f, 1f, Mathf.Clamp(distance / 1100f, 0.55f, 0.95f)).Bind(t =>
            {
                float arc = 4f * t * (1f - t);
                Vector2 ground = Vector2.LerpUnclamped(from, to, t);
                ballShadow.localPosition = ground;
                ballShadow.localScale = Vector3.one * (1f - 0.5f * arc);
                ball.localPosition = ground + new Vector2(0f, height * arc);
                ball.localScale = Vector3.one * (1f + 0.7f * arc);
                ball.localEulerAngles = new Vector3(0f, 0f, -900f * t);
            }));
            ballShadow.gameObject.SetActive(false);

            // Squash on the lip, then sink out of sight.
            await Play(LMotion.Create(0f, 1f, 0.28f).WithEase(Ease.InQuad).Bind(t =>
            {
                ball.localScale = new Vector3(1f - 0.5f * t, 1f - 0.75f * t, 1f);
                ball.localPosition = to + new Vector2(0f, -5f * t);
            }));
            ball.gameObject.SetActive(false);
        }

        private Awaitable Play(MotionHandle motion) => motion.AddTo(this).ToAwaitable(destroyCancellationToken);

        private void SlideBars(bool show, float duration)
        {
            Slide(topBar, _topRest.y, topBar.rect.height + 250f, show, duration);
            Slide(bottomBar, _bottomRest.y, -(bottomBar.rect.height + 250f), show, duration);
        }

        private void Slide(RectTransform bar, float rest, float offset, bool show, float duration)
        {
            float hidden = rest + offset;
            LMotion.Create(show ? hidden : rest, show ? rest : hidden, duration)
                .WithEase(show ? Ease.OutBack : Ease.InBack)
                .BindToAnchoredPositionY(bar)
                .AddTo(this);
        }

        private Vector2 ContentPoint(RectTransform target) => map.content.InverseTransformPoint(target.position);

        // The content's pivot is at its bottom, so its anchored y is minus how far the map has scrolled up.
        private float ScrollTarget(Vector2 contentPoint)
        {
            float view = map.viewport.rect.height;
            float overflow = Mathf.Max(map.content.rect.height - view, 0f);
            return Mathf.Clamp(view * focusHeight - contentPoint.y, -overflow, 0f);
        }

        private Vector2 IrisPoint(RectTransform target)
        {
            RectTransform rect = iris.rectTransform;
            return Rect.PointToNormalized(rect.rect, rect.InverseTransformPoint(target.position));
        }

        private float IrisCoverRadius()
        {
            Vector2 size = iris.rectTransform.rect.size;
            Vector4 centre = _iris.GetVector(IrisCenter);
            float x = Mathf.Max(centre.x, 1f - centre.x) * size.x;
            float y = Mathf.Max(centre.y, 1f - centre.y) * size.y;
            return Mathf.Sqrt(x * x + y * y) + 60f; // past the feathered ring
        }

        private void SetIris(bool on, float radius)
        {
            _iris.SetFloat(IrisRadius, radius);
            iris.enabled = on; // when open it would only cost a full-screen pass
        }
    }
}
