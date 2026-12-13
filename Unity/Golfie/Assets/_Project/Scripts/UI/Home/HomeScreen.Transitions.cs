using Golfie.Contracts;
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
            RectTransform hole = _courseMap.HoleAt(_next);
            map.StopMovement();
            map.content.anchoredPosition = new Vector2(map.content.anchoredPosition.x, ScrollTarget(ContentPoint(hole)));
            yield return Play(SlideBars(true, 0.6f).Join(_iris.Animate(hole, RevealDuration)).Run());
            iris.gameObject.SetActive(false);
            _transitioning = false;
            RefreshHome();
        }

        private void RefreshHome()
        {
            if (_refreshMapPending) RefreshMap();
            ShowPendingGift();
            _ads?.SetBanner(AdPlacement.MapBanner, true);
            ShowRewardCoins();
        }

        private IEnumerator Choose(int index)
        {
            _transitioning = true;
            _iris.Prepare(opening: false);
            map.StopMovement();
            RectTransform target = _courseMap.HoleAt(index);
            Vector2 from = ContentPoint(_courseMap.HoleAt(index - 1));
            Vector2 to = ContentPoint(target);

            yield return Play(SlideBars(false, 0.35f)
                .Join(LMotion.Create(map.content.anchoredPosition.y, ScrollTarget((from + to) * 0.5f), 0.45f)
                    .WithEase(Ease.InOutCubic).BindToAnchoredPositionY(map.content))
                .Run());
            yield return _courseMap.ShootBall(from, to).ToYieldInstruction();
            yield return Play(LSequence.Create()
                .Append(LMotion.Punch.Create(Vector3.one, Vector3.one * 0.4f, 0.45f).WithOnCancel(() => { if (target) target.localScale = Vector3.one; }).BindToLocalScale(target))
                .Join(_iris.Animate(target, 0.65f)).Run());
            _transitioning = false;
            if (!IsReady) yield break;
            var courses = _economy.Courses;
            if (MapChanged || index >= courses.Count || courses[index].Id != _courseMap[index].Course.Id)
            {
                // A new assignment removed or moved the chosen course during the shot.
                Show();
                yield break;
            }
            SetMapVisible(false);
            levelChosen.Invoke(courses[index]);
#if !UNITY_EDITOR && !UNITY_INCLUDE_INSTRUMENTATION
            // A release build has no manual scorecard to reopen the map.
            if (!_transitioning) Show();
#endif
        }

        // The closed iris covers the entire menu. Culling it keeps the map and bar layouts intact.
        private void SetMapVisible(bool visible)
        {
            mapCanvas.enabled = visible;
            bars.alpha = visible ? 1f : 0f;
            bars.blocksRaycasts = visible;
        }

        private IEnumerator Play(MotionHandle motion)
        {
            _motion = motion;
            return motion.ToYieldInstruction();
        }

        private MotionSequenceBuilder SlideBars(bool show, float duration)
        {
            return LSequence.Create()
                .Append(Slide(topBar, _topRest, topBar.rect.height + barClearance))
                .Join(Slide(bottomBar, _bottomRest, -(bottomBar.rect.height + barClearance)));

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
