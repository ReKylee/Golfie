using System.Collections;
using LitMotion;
using LitMotion.Extensions;
using UnityEngine;

namespace Golfie.UI
{
    public sealed partial class HomeScreen
    {
        private IEnumerator Reveal()
        {
            yield return null; // Let the canvas take the screen's size.
            RectTransform hole = _next >= 0 ? levels[_next].Hole : tee;
            map.StopMovement();
            map.content.anchoredPosition = new Vector2(map.content.anchoredPosition.x, ScrollTarget(ContentPoint(hole)));
            yield return Play(SlideBars(true, 0.6f).Join(_iris.Animate(hole, RevealDuration)).Run());
            iris.gameObject.SetActive(false);
            _transitioning = false;
            if (_refreshMapPending) RefreshMap();
            RefreshSync();
            ShowPendingGift();
            ShowRewardCoins();
        }

        private IEnumerator Choose(int index)
        {
            _transitioning = true;
            _iris.Prepare(opening: false);
            map.StopMovement();
            RectTransform target = levels[index].Hole;
            Vector2 from = ContentPoint(index > 0 ? levels[index - 1].Hole : tee);
            Vector2 to = ContentPoint(target);

            yield return Play(SlideBars(false, 0.35f)
                .Join(LMotion.Create(map.content.anchoredPosition.y, ScrollTarget((from + to) * 0.5f), 0.45f)
                    .WithEase(Ease.InOutCubic).BindToAnchoredPositionY(map.content))
                .Run());
            yield return ShootBall(from, to);
            yield return Play(LSequence.Create()
                .Append(LMotion.Punch.Create(Vector3.one, Vector3.one * 0.4f, 0.45f).WithOnCancel(() => { if (target) target.localScale = Vector3.one; }).BindToLocalScale(target))
                .Join(_iris.Animate(target, 0.65f)).Run());
            _transitioning = false;
            levelChosen.Invoke(levels[index].Course);
        }

        private IEnumerator ShootBall(Vector2 from, Vector2 to)
        {
            float distance = Vector2.Distance(from, to);
            float height = Mathf.Clamp(distance * 0.5f, 140f, 420f);
            ball.gameObject.SetActive(true);
            ballShadow.gameObject.SetActive(true);

            float duration = Mathf.Clamp(distance / 1100f, 0.55f, 0.95f);
            yield return Play(LMotion.Create(0f, 1f, duration).Bind(Fly));
            ballShadow.gameObject.SetActive(false);
            yield return Play(LMotion.Create(0f, 1f, 0.28f).WithEase(Ease.InQuad).Bind(Sink));
            ball.gameObject.SetActive(false);

            void Fly(float t)
            {
                float arc = 4f * t * (1f - t);
                Vector2 ground = Vector2.LerpUnclamped(from, to, t);
                ballShadow.localPosition = ground;
                ballShadow.localScale = Vector3.one * (1f - 0.5f * arc);
                ball.localPosition = ground + new Vector2(0f, height * arc);
                ball.localScale = Vector3.one * (1f + 0.7f * arc);
                ball.localEulerAngles = new Vector3(0f, 0f, -900f * t);
            }

            void Sink(float t)
            {
                ball.localScale = new Vector3(1f - 0.5f * t, 1f - 0.75f * t, 1f);
                ball.localPosition = to + new Vector2(0f, -5f * t);
            }
        }

        private IEnumerator Play(MotionHandle motion)
        {
            _motion = motion;
            return motion.ToYieldInstruction();
        }

        private MotionSequenceBuilder SlideBars(bool show, float duration)
        {
            return LSequence.Create()
                .Append(Slide(topBar, _topRest, topBar.rect.height + 250f))
                .Join(Slide(bottomBar, _bottomRest, -(bottomBar.rect.height + 250f)));

            MotionHandle Slide(RectTransform bar, float rest, float offset)
            {
                float hidden = rest + offset;
                return LMotion.Create(show ? hidden : rest, show ? rest : hidden, duration)
                    .WithEase(show ? Ease.OutBack : Ease.InBack)
                    .BindToAnchoredPositionY(bar);
            }
        }

        private Vector2 ContentPoint(RectTransform target) => map.content.InverseTransformPoint(target.position);

        // The content's pivot is at its bottom, so its anchored y is minus how far the map has scrolled up.
        private float ScrollTarget(Vector2 contentPoint)
        {
            float view = map.viewport.rect.height;
            float overflow = Mathf.Max(map.content.rect.height - view, 0f);
            return Mathf.Clamp(view * focusHeight - contentPoint.y, -overflow, 0f);
        }
    }
}
