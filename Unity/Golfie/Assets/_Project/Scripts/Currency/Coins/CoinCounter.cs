using _Project.Scripts.Services;
using _Project.Scripts.Services.Save;
using TMPro;
using UnityEngine;

namespace _Project.Scripts.Currency.Coins
{
    public class CoinCounter : MonoBehaviour
    {
        [SerializeField] private TMP_Text coinCounter;

        private void Start() => Refresh();

        public async void Refresh() => ShowBalance(await ServiceProvider.Save.LoadAsync(SaveKeys.Coins));

        // TODO(security): Keep Add local to the prototype. Online, refresh the balance after a confirmed server claim.
        public async void Add(int amount)
        {
            ISaveService save = ServiceProvider.Save;
            int balance = checked(await save.LoadAsync(SaveKeys.Coins) + amount);
            await save.SaveAsync(SaveKeys.Coins, balance);
            ShowBalance(balance);
        }

        private void ShowBalance(int balance)
        {
            if (this && coinCounter)
                coinCounter.text = balance.ToString();
        }
    }
}