using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Nox.Users.Runtime.Networks {
	/// <summary>
	/// A WebAuthn ceremony the server started: the handle to give back when finishing it, and the options the
	/// authenticator runs on.
	/// </summary>
	public class PasskeyCeremony {
		public string ceremony_id;
		public JToken options;

		public bool IsValid()
			=> !string.IsNullOrEmpty(ceremony_id) && options != null;

		public string OptionsJson
			=> options?.ToString(Formatting.None);

		public override string ToString()
			=> $"{GetType().Name}[ceremony_id={ceremony_id}]";
	}
}
