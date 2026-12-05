using Golfie.UI;
using UnityEditor;
using UnityEngine;

namespace Golfie.Editor
{
    internal static class PreviewMenus
    {
        private const string RewardMenu = "CONTEXT/HomeScreen/Preview Daily Reward";

        [MenuItem(RewardMenu, true)]
        private static bool CanPreviewReward(MenuCommand command) =>
            command.context is HomeScreen home && Application.IsPlaying(home.gameObject) && home.IsReady;

        [MenuItem(RewardMenu)]
        private static void PreviewReward(MenuCommand command)
        {
            if (CanPreviewReward(command))
                ((HomeScreen)command.context).ShowDailyReward();
        }
    }
}
