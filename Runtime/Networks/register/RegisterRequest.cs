using Newtonsoft.Json.Linq;
using Nox.CCK.Utils;

namespace Nox.Users.Runtime.Networks {
	public class RegisterRequest : INoxObject {
		internal string Username;
		internal string Display;
		internal string Password;
		internal string Email;
		internal string PublicKey;

		public JObject ToJson() {
			var obj = new JObject {
				["username"] = Username,
				["display"]  = Display,
				["password"] = Password
			};

			if (!string.IsNullOrEmpty(Email))
				obj["email"] = Email;

			if (!string.IsNullOrEmpty(PublicKey))
				obj["public_key"] = PublicKey;

			return obj;
		}

		public RegisterRequest SetUsername(string username) {
			Username = username;
			return this;
		}

		public RegisterRequest SetDisplay(string display) {
			Display = display;
			return this;
		}

		public RegisterRequest SetPassword(string password) {
			Password = password;
			return this;
		}

		public RegisterRequest SetEmail(string email) {
			Email = email;
			return this;
		}

		public RegisterRequest SetPublicKey(string publicKey) {
			PublicKey = publicKey;
			return this;
		}

		public override string ToString()
			=> $"{GetType().Name}[username={Username}, display={Display}]";
	}
}
