#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using Golfie.Contracts;
using Golfie.Services;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.UI
{
    public sealed partial class HomeScreen
    {
        [SerializeField, Required] private Scorecard scorecardPrefab;
        private Scorecard _scorecard;

        // Manual result tooling until the course prefabs are playable.
        public void Practice(CourseDefinition course)
        {
            _transitioning = true;
            if (!_scorecard) _scorecard = Instantiate(scorecardPrefab, iris.transform);
            int hole = ServiceProvider.Economy.Courses.IndexOf(course.Id) + 1;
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
