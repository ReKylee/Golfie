using Golfie.Contracts;

namespace Golfie.Services
{
    internal sealed class ConfigAssignedEvent : Unity.Services.Analytics.Event
    {
        internal ConfigAssignedEvent(SessionInfo session) : base("golfie_config_assigned")
        {
            SetParameter("assignmentId", session.AssignmentId ?? string.Empty);
            SetParameter("configAssignmentHash", session.ConfigAssignmentHash);
            SetParameter("rulesVersion", session.Definition.Version);
        }
    }
}
