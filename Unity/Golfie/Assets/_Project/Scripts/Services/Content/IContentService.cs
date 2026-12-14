using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy;

namespace Golfie.Services
{
    public interface IShopContent
    {
        Task<IReadOnlyDictionary<string, Item>> LoadShopAsync(EconomyDefinition definition);
    }

    public interface IContentInstaller
    {
        /// <summary>
        /// Stages the assignment and any items still owned after a sale. Restore uses installed assets only.
        /// </summary>
        Task PrepareAsync(EconomyDefinition definition, IReadOnlyDictionary<string, int> progress,
            bool allowDownload);
    }

    /// <summary>
    /// Owns the native content shared by the current installation and the visible player interface.
    /// </summary>
    public interface IContentService : IShopContent, IContentInstaller, IDisposable { }
}
