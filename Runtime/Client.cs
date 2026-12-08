using System;
using Cysharp.Threading.Tasks;
using Nox.CCK.Mods.Cores;
using Nox.CCK.Mods.Events;
using Nox.CCK.Mods.Initializers;
using Nox.CCK.Utils;
using Nox.UI;
using Nox.UI.Declarative;
using Nox.Users.Runtime.Clients;

namespace Nox.Users.Runtime {
	public class Client : IClientModInitializer {
		internal static IUiAPI UiAPI
			=> Main.Instance.CoreAPI.ModAPI
				.GetMod("ui")
				.GetInstance<IUiAPI>();

		public static T GetAsset<T>(ResourceIdentifier path) where T : UnityEngine.Object
			=> Instance.CoreAPI.AssetAPI.GetAsset<T>(path);

		public static UniTask<T> GetAssetAsync<T>(ResourceIdentifier path) where T : UnityEngine.Object
			=> Main.Instance.CoreAPI.AssetAPI.GetAssetAsync<T>(path);

		internal static Client Instance;
		internal IClientModCoreAPI CoreAPI;

		private uint[] _documents = Array.Empty<uint>();

		public void OnInitializeClient(IClientModCoreAPI api) {
			Instance = this;
			CoreAPI = api;

			var documents = UiAPI?.Documents;

			if (documents != null)
				_documents = new[] {
					documents.Register(new DocumentGenerator(AuthPage.Create)),
					documents.Register(new DocumentGenerator(UserDocument.Create)),
					documents.Register(AccountWidget.Generator())
				};
		}

		public void OnDisposeClient() {
			foreach (var document in _documents)
				UiAPI?.Documents?.Unregister(document);

			_documents = Array.Empty<uint>();

			CoreAPI = null;
			Instance = null;
		}
	}
}
