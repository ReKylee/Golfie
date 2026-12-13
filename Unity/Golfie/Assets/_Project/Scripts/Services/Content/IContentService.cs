using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy;

namespace Golfie.Services
{
    /// <summary>
    /// Owns the native content shared by the current installation and the visible player interface.
    /// </summary>
    public interface IContentService : IDisposable
    {
        Task PrepareAsync(EconomyDefinition definition);
        Task<IReadOnlyDictionary<string, Item>> LoadShopAsync(EconomyDefinition definition);
    }
}
