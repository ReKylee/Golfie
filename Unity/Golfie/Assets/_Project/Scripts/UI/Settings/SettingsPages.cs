using Golfie.Services;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Opens the mixer first. Local players see a practice pass in place of the account tabs.
    /// </summary>
    public sealed class SettingsPages : MonoBehaviour
    {
        [SerializeField, Required] private GameObject tabs, practicePass;
        [SerializeField, Required] private Toggle sound;

        private void OnEnable()
        {
            bool local = ServiceProvider.Account?.LocalOnly != false;
            tabs.SetActive(!local);
            practicePass.SetActive(local);
            sound.isOn = true;
        }
    }
}
