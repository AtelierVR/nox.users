using Nox.CCK.Security;

namespace Nox.Users.Runtime {
	/// <summary>
	/// The passkey ceremonies of this mod: one instance, created the first time a page needs it and opened with the
	/// library API of this mod, so the native plugin is loaded for this mod alone.
	/// </summary>
	internal static class Passkeys {
		private static Client _owner;
		private static Passkey _instance;

		internal static Passkey Instance {
			get {
				var client = Client.Instance;

				if (client == null || client.CoreAPI == null)
					return null;

				if (_instance == null || !ReferenceEquals(_owner, client)) {
					_owner = client;
					_instance = Passkey.Create(client.CoreAPI.LibAPI);
				}

				return _instance;
			}
		}
	}
}
