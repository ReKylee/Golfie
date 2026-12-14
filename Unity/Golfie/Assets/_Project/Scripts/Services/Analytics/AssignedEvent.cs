using Golfie.Contracts;
using Unity.Services.Analytics;

namespace Golfie.Services
{
    /// <summary>
    /// Every event attributes its outcome to the assignment that supplied its terms.
    /// </summary>
    internal class AssignedEvent : Event
    {
        internal AssignedEvent(SessionInfo session)
            : this("golfie_config_assigned", session.AssignmentId, session.ConfigAssignmentHash) { }

        protected AssignedEvent(string name, string assignment, string hash) : base(name)
        {
            SetParameter("assignmentId", assignment ?? string.Empty);
            SetParameter("configAssignmentHash", hash ?? string.Empty);
        }
    }
}
