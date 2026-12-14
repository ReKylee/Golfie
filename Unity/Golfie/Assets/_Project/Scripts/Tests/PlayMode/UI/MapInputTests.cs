using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Golfie.Economy.Tests;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class MapInputTests : GameSceneFixture
    {
        [UnityTest]
        public IEnumerator MapBackgroundReceivesDragsAfterTheReveal()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);

            var scroll = home.GetComponent<MapViewport>().Scroll;
            Assert.That(home.GetComponentsInChildren<CourseMap>(true), Has.Length.EqualTo(1),
                "The bundled assignment must reuse the embedded map.");
            var events = home.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<EventSystem>()).Single();
            var canvas = scroll.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Assert.That(scroll.IsActive(), Is.True);
            Assert.That(scroll.vertical, Is.True);
            Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));

            // Check empty map space on both sides, so course buttons cannot hide a missing input surface.
            foreach (float x in new[] { 0.1f, 0.9f })
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = 0.5f;
                Canvas.ForceUpdateCanvases();
                yield return null;
                Rect viewport = scroll.viewport.rect;
                var local = new Vector2(Mathf.Lerp(viewport.xMin, viewport.xMax, x), viewport.center.y);
                Vector2 start = RectTransformUtility.WorldToScreenPoint(camera, scroll.viewport.TransformPoint(local));
                var pointer = new PointerEventData(events)
                {
                    pointerId = 0,
                    button = PointerEventData.InputButton.Left,
                    position = start,
                    pressPosition = start
                };
                var hits = new List<RaycastResult>();
                events.RaycastAll(pointer, hits);
                var hit = hits.FirstOrDefault(result => result.gameObject);
                Assert.That(hit.gameObject, Is.Not.Null, "The map needs a raycast target across its viewport.");
                var recipient = ExecuteEvents.GetEventHandler<IDragHandler>(hit.gameObject);
                Assert.That(recipient, Is.SameAs(scroll.gameObject),
                    $"A drag over the map hit '{hit.gameObject.name}' instead of reaching its ScrollRect.");

                pointer.pointerPressRaycast = hit;
                pointer.pointerCurrentRaycast = hit;
                pointer.pointerDrag = recipient;
                float before = scroll.content.anchoredPosition.y;
                ExecuteEvents.Execute(recipient, pointer, ExecuteEvents.initializePotentialDrag);
                ExecuteEvents.Execute(recipient, pointer, ExecuteEvents.beginDragHandler);
                try
                {
                    pointer.dragging = true;
                    pointer.position = RectTransformUtility.WorldToScreenPoint(camera,
                        scroll.viewport.TransformPoint(local + Vector2.up * 100f));
                    pointer.delta = pointer.position - start;
                    ExecuteEvents.Execute(recipient, pointer, ExecuteEvents.dragHandler);
                    Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(before + 1f),
                        "A routed drag must move the map's content.");
                }
                finally
                {
                    ExecuteEvents.Execute(recipient, pointer, ExecuteEvents.endDragHandler);
                    scroll.StopMovement();
                }
            }
        }
    }
}
