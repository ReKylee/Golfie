using System.Globalization;
using System.Threading.Tasks;
using Golfie.Save;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;

namespace Golfie.Cloud
{
    /// <summary>
    /// Only the Scheduler trigger can request a broadcast. Clients resolve their own assignments.
    /// </summary>
    public sealed class AssignmentNotifications
    {
        private readonly IPushClient _push;

        public AssignmentNotifications(IPushClient push) => _push = push;

        [CloudCodeFunction("NotifyAssignmentChanged", Access.Service)]
        public async Task NotifyAssignmentChanged([CloudCodeService] IExecutionContext context, long boundary)
        {
            await _push.SendProjectMessageAsync(context, boundary.ToString(CultureInfo.InvariantCulture),
                SaveKeys.AssignmentChanged);
        }
    }
}
