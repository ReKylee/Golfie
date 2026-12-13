using System;
using System.Globalization;
using Golfie.Contracts;
using Newtonsoft.Json.Linq;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Editor.Economy
{
    internal enum Workspace { Overview, Economy, Courses, Shop, Abilities, Events, Advertising, Insights, Schemas, Deployment, Development }

    /// <summary>
    /// Defines the Editor location and naming of each independently authored domain.
    /// The shared contract determines the type of an existing key.
    /// </summary>
    internal readonly struct AuthoringDomain
    {
        internal readonly Workspace Page;
        internal readonly string Folder;
        private readonly string _prefix;
        internal bool CanCreate => _prefix != null;

        private AuthoringDomain(Workspace page, string folder = "", string prefix = null)
        {
            Page = page;
            Folder = folder;
            _prefix = prefix;
        }

        internal static AuthoringDomain For(string key) => For(Domains.TypeOf(key));

        internal static AuthoringDomain For(Type type)
        {
            if (type == typeof(ShopCatalogDefinition)) return new(Workspace.Shop, "ShopCatalogs/", "shop_");
            if (type == typeof(CourseCatalogDefinition)) return new(Workspace.Courses, "Courses/", "courses_");
            if (type == typeof(AbilityDefinition)) return new(Workspace.Abilities, "Abilities/", "ability_");
            return new(type == typeof(AdvertisingDefinition) ? Workspace.Advertising : Workspace.Economy);
        }

        internal string Key(JObject value) => CanCreate
            ? Domains.ActivePrefix + _prefix + value.Value<string>(nameof(AbilityDefinition.Id))
            : throw new InvalidOperationException("This domain has only one active configuration.");

        internal static string Title(string key)
        {
            var domain = For(key);
            string name = key.Substring(Domains.ActivePrefix.Length + (domain._prefix?.Length ?? 0)).Replace('_', ' ');
            if (domain.Page == Workspace.Courses) name += " courses";
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name);
        }
    }
}
