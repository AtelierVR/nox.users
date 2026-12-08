using System;
using Newtonsoft.Json;
using Nox.CCK.Utils;

namespace Nox.Users.Runtime.Networks {
	[Serializable]
	// ReSharper disable InconsistentNaming
	public class VerificationMethod : INoxObject {
		public string type;
		public string name;
		public string description;
		public bool enabled;
		public VerificationMethodDetails details;

		public string GetId()
			=> type;

		public string GetTitle()
			=> name;

		public bool IsEnabled()
			=> enabled;

		public string GetDescription()
			=> description;

		public bool CanSend()
			=> details?.sendable ?? false;

		/// <summary>What the method asks the client for: <c>code</c>, or <c>passkey</c> to approve.</summary>
		public string GetInputType()
			=> details?.input?.type
				?? (details?.code != null ? "code" : null);

		/// <summary>Characters the server expects in the code, 6 when it does not say.</summary>
		public int GetCodeLength()
			=> details?.input?.length
				?? details?.code?.length
				?? 6;

		/// <summary>Charset of the code: <c>numeric</c> unless the server says otherwise.</summary>
		public string GetCharset()
			=> details?.input?.charset
				?? details?.code?.type;

		/// <summary>The page can type a code: it cannot approve a passkey.</summary>
		public bool UsesCode()
			=> IsTotp()
			   || IsEmail()
			   || GetInputType() == "code"
			   || details?.code != null;

		public bool IsPasskey()
			=> type == "passkey"
				|| GetInputType() == "passkey";

		public bool IsTotp()
			=> type == "totp";

		public bool IsEmail()
			=> type == "email";

		public override string ToString()
			=> $"{GetType().Name}[type={type}, name={name}, enabled={enabled}]";
	}

	[Serializable]
	public class VerificationMethodDetails {
		public bool sendable;
		public VerificationMethodData data;
		public VerificationMethodCode code;
		public VerificationInput input;
	}

	[Serializable]
	public class VerificationMethodData {
		public int target;
	}

	[Serializable]
	public class VerificationMethodCode {
		public int length;
		public string type;
	}

	/// <summary>
	/// What the method asks the client for: a <c>code</c> with its length and charset, or a <c>passkey</c> with the
	/// route to call.
	/// </summary>
	[Serializable]
	public class VerificationInput : INoxObject {
		public string type;
		public int length;
		public string charset;

		[JsonProperty("base")]
		public string Base;

		public override string ToString()
			=> $"{GetType().Name}[type={type}, length={length}, charset={charset}]";
	}
}
