using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[DataContract]
#if !GOLFIE_CLOUD
	[CreateAssetMenu(menuName = "Golfie/Shop/Catalog")]
#endif
	public sealed class ShopCatalog
#if !GOLFIE_CLOUD
		: ScriptableObject
#endif
	{
		[DataMember(IsRequired = true), SerializeField, InlineProperty, LabelText("Catalog availability")]
		[Tooltip("Both the catalog and the selected offer must be open for checkout.")]
		private SaleWindow window = default;

#if !GOLFIE_CLOUD
		[SerializeReference]
#endif
		[DataMember(IsRequired = true), LabelText("Offers")]
		[Tooltip("Each listing ID must be unique across all catalogs. Multiple offers can grant the same item.")]
		private ShopOffer[] offers = Array.Empty<ShopOffer>();

		// Offers own the data. The index stores only positions in this catalog.
		[NonSerialized] private volatile Dictionary<string, int> _rows;

#if UNITY_EDITOR
		private void OnValidate() => _rows = null;
#endif

		internal bool TryGetRow(string id, out int row)
		{
			var rows = _rows;
			if (rows == null)
			{
				rows = new Dictionary<string, int>(offers.Length, StringComparer.Ordinal);
				for (int i = 0; i < offers.Length; i++)
				{
					string key = offers[i]?.CatalogListingId;
					if (key != null && !rows.TryAdd(key, i))
						rows[key] = -1;
				}
				_rows = rows;
			}
			return rows.TryGetValue(id, out row);
		}

		public SaleWindow Window => window;
		public IReadOnlyList<ShopOffer> Offers => offers;
	}
}
