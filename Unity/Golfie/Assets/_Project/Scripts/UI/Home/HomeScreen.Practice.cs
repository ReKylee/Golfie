#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using System;
using Golfie.Courses;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.UI
{
    public sealed partial class HomeScreen
    {
        [SerializeField, Required] private Scorecard scorecardPrefab;
        private Scorecard _scorecard;

        // Manual result tooling until the course prefabs are playable.
        public void Practice(Course course)
        {
            _transitioning = true;
            if (!_scorecard) _scorecard = Instantiate(scorecardPrefab, iris.transform);
            int hole = Array.FindIndex(levels, node => node.Course == course) + 1;
            _scorecard.Open(course, hole, ReturnHome);
        }

        private void ReturnHome()
        {
            _transitioning = false;
            Show();
        }
    }
}
#endif
