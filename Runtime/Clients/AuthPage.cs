using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.CCK.Utils;
using Newtonsoft.Json.Linq;
using TMPro;
using Nox.Servers;
using Nox.UI.Declarative;
using Nox.UI.Declarative.Layouts;
using Nox.Users.Runtime.Networks;
using UnityEngine;
using UnityEngine.Networking;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.Users.Runtime.Clients {
	/// <summary>
	/// Authentication page: a themed background with a centred card, like the website. The first step asks for
	/// the server and checks it is reachable, the second one signs in or registers, then the verification code
	/// the server asked for. An identifier given as <c>user@server</c> fills both fields at once.
	/// </summary>
	public sealed class AuthPage : UiDocument {
		private enum Step {
			Server,
			SignIn,
			Register,
			Verification
		}

		internal AuthPage(IContext context) : base(context) { }

		public static string GetStaticKey()
			=> "authentication";

		internal static IDocument Create(IContext context)
			=> context?.Path == GetStaticKey()
				? new AuthPage(context).Build()
				: null;

		public override string Path
			=> GetStaticKey();

		public override string Title
			=> "@localizations/auth.title";

		private const float MODAL_WIDTH = 520f;
		private const float NOTE_WIDTH = MODAL_WIDTH * 0.85f;
		private const float MODAL_DEPTH = -5f;

		private Step _step = Step.Server;
		private Step _next = Step.SignIn;
		private IServer _server;
		private string _address = string.Empty;
		private string _username = string.Empty;
		private string _password = string.Empty;
		private string _display = string.Empty;
		private string _email = string.Empty;
		private string _confirmation = string.Empty;
		private string _code = string.Empty;
		private VerificationMethod[] _methods = Array.Empty<VerificationMethod>();
		private int _methodIndex;
		private bool _sending;
		private bool _picked;
		private bool _sent;
		private string _error;
		private bool _busy;
		private bool _hoverAction;
		private bool _refresh;
		private bool _passkeySupported;
		private TextMeshProUGUI _primaryLabel;
		private LoginRequest _pending;
		private CancellationTokenSource _pendingSource;
		private string _docKey;
		private string _docBody;
		private string _docError;
		private bool _docLoading;
		private CancellationTokenSource _docSource;
		private CancellationTokenSource _configSource;

		public override UiNode Render(IContext context)
			=> _docKey == null
				? AuthScreen()
				: DocScreen();

		private UiNode AuthScreen()
			=> Ui.Element(
				"screen",
				Screen(),
				Ui.Image(
					Background,
					Ui.Props(
						("fit", "cover"),
						("width", "fill"),
						("height", "fill"),
						("raycast", false)
					)
				),
				Ui.Column(
					Ui.Props(
						("width", "fill"),
						("height", "fill"),
						("gap", "@dimen/gap-lg"),
						("align", "middle-center")
					),
					Ui.Element(
						"column",
						Modal(),
						Header(),
						Notice(),
						PasskeySection(),
						Fields(),
						Actions()
					),
					LegalNote()
				)
			);

		/// <summary>
		/// The document opened from the page: the same screen, widened to most of the viewport, holding the
		/// parsed markdown in a scrolling area.
		/// </summary>
		private UiNode DocScreen()
			=> Ui.Element(
				"screen",
				Screen(),
				Ui.Image(
					Background,
					Ui.Props(
						("fit", "cover"),
						("width", "fill"),
						("height", "fill"),
						("raycast", false)
					)
				),
				Ui.Element(
					"column",
					DocModal(),
					Ui.Element(
						"column",
						Ui.Props(
							("width", "fill"),
							("height", "fill"),
							("padding", "@dimen/padding-md"),
							("gap", "@dimen/padding-lg")
						),
						DocHeader(),
						DocContent()
					)
				)
			);

		private static UiProps Screen()
			=> Ui.Props(
				("width", "fill"),
				("height", "fill"),
				("padding", 0),
				("gap", 0),
				("mask", true),
				("src", "@drawable/panel"),
				("slice", true),
				("ppu", "@number/ppu-lg"),
				("border", "@color/outline")
			);

		private const string DEFAULT_BACKGROUND = "users:textures/auth_background.png";

		/// <summary>Image behind the card: the one the server advertises, or the one shipped with the module.</summary>
		private string Background {
			get {
				var advertised = _server?.Metadata?.Background;

				return string.IsNullOrEmpty(advertised)
					? DEFAULT_BACKGROUND
					: advertised;
			}
		}

		public override void Dispose() {
			_pendingSource?.Cancel();
			_pendingSource?.Dispose();
			_pendingSource = null;
			_docSource?.Cancel();
			_docSource?.Dispose();
			_docSource = null;
			_configSource?.Cancel();
			_configSource?.Dispose();
			_configSource = null;
			_server = null;
			_pending = null;
		}

		private static UiProps Modal() {
			var props = UiLayout.FluidSurface();
			props["width"] = MODAL_WIDTH;
			props["height"] = "auto";
			props["padding"] = "@dimen/gap-xl";
			props["gap"] = "@dimen/gap-xxl";
			props["align"] = "top-left";
			props["z"] = MODAL_DEPTH;
			return props;
		}

		private static UiProps DocModal() {
			var props = UiLayout.FluidSurface();
			props["width"] = "60%";
			props["height"] = "80%";
			props["padding"] = 0f;
			props["gap"] = 0;
			props["align"] = "top-left";
			return props;
		}

		private UiNode Header()
			=> Ui.Row(
				Ui.Props(
					("width", "fill"),
					("height", "auto"),
					("gap", "@dimen/padding"),
					("align", "middle-left")
				),
				_step == Step.Server ? null : BackButton(),
				Ui.Column(
					Ui.Props(
						("gap", "@dimen/padding-sm"),
						("width", "fill"),
						("height", "auto"),
						("align", "middle-center")
					),
					Ui.Text(HeaderTitle, Ui.Props(
						("style", UiLayout.TITLE_STYLE),
						("size", "@number/size-display"),
						("width", "80%"),
						("align", "middle-center")
					)),
					SubtitleText()
				),
				// Empty square on the other side of the back arrow, so the title stays centred. A spacer grows, so
				// the balance is a panel with the size of the button.
				_step == Step.Server
					? null
					: Ui.Panel(Ui.Props(
						("width", "@number/height-icon-button"),
						("height", "@number/height-icon-button")
					))
			);

		/// <summary>Step back towards the server address, on the left of the header.</summary>
		private UiNode BackButton()
			=> Ui.Button(
				null,
				Back,
				Ui.Props(
					("style", UiLayout.GHOST_STYLE),
					("ppu", "@number/ppu-sm"),
					("width", "@number/height-icon-button"),
					("height", "@number/height-icon-button"),
					("padding", 0),
					("icon", "icons/left.png"),
					("icon-size", "@number/size-subtitle")
				)
			);

		/// <summary>
		/// Back towards the step before: the account steps return to the server address they share, the
		/// verification returns to the credentials that asked for it.
		/// </summary>
		private void Back() {
			switch (_step) {
				case Step.SignIn:
				case Step.Register:
					Switch(Step.Server);
					break;
				case Step.Verification:
					// The dialog goes back to its list of methods before it gives up on the login.
					if (_picked && _methods.Length > 1) {
						_picked = false;
						_code = string.Empty;
						_error = null;
						_sent = false;
						Refresh();
						return;
					}

					Switch(Step.SignIn);
					break;
			}
		}

		/// <summary>
		/// The site's consent line, under the card: a little narrower than the card so it reads as its own strip,
		/// on the translucent surface the widgets of the home page use so the image behind stays visible.
		/// </summary>
		private UiNode LegalNote()
			=> Ui.Column(
				Ui.Props(
					("src", "@drawable/panel"),
					("slice", true),
					("ppu", "@number/size-caption"),
					("background", "@color/control-inverse"),
					("border", "@color/outline"),
					("width", NOTE_WIDTH),
					("height", "auto"),
					("align", "middle-center"),
					("padding", "@dimen/edge-list"),
					("z", MODAL_DEPTH)
				),
				Ui.Text(
					"@localizations/auth.legal.notice",
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/text-muted"),
						("width", "fill"),
						("align", "middle-center"),
						("wrap", true),
						("rich", true),
						("link-hover", "@color/text"),
						("onLink", new Action<string>(OpenDoc))
					)
				)
			);

		private UiNode DocHeader()
			=> Ui.Row(
				Ui.Props(
					("width", "fill"),
					("height", "auto"),
					("gap", "@dimen/padding"),
					("align", "middle-left"),
					("padding", "@dimen/padding-md,@dimen/padding-md,@dimen/padding-md,0")
				),
				Ui.Text(DocTitle, Ui.Props(
					("style", UiLayout.TITLE_STYLE),
					("size", "@number/size-heading"),
					("width", "fill")
				)),
				Ui.Button(
					null,
					CloseDoc,
					Ui.Props(
						("style", UiLayout.GHOST_STYLE),
						("ppu", "@number/ppu-sm"),
						("width", "@number/height-icon-button"),
						("height", "@number/height-icon-button"),
						("padding", 0),
						("icon", "icons/close.png"),
						("icon-size", "@number/size-body")
					)
				)
			);

		private string DocTitle
			=> _docKey switch {
				"privacy" => "@localizations/auth.doc.privacy",
				"rules" => "@localizations/auth.doc.rules",
				"terms" => "@localizations/auth.doc.terms",
				_ => null
			};

		private UiNode DocContent() {
			if (_docError != null)
				return Ui.Text(_docError, Ui.Props(
					("style", UiLayout.CAPTION_STYLE),
					("color", "@color/danger"),
					("wrap", true)
				));

			if (_docLoading)
				return Ui.Text("@localizations/auth.doc.loading", Ui.Props(
					("style", UiLayout.CAPTION_STYLE),
					("color", "@color/text-muted")
				));

			return Ui.Scroll(
				Ui.Props(
					("vertical", true),
					("width", "fill"),
					("height", "fill"),
					("padding", "@dimen/edge-rail"),
					("scrollbar", "@color/surface")
				),
				Ui.Document(_docBody, Ui.Props(
					("size", "@number/size-body"),
					("wrap", true),
					("link-hover", "@color/text"),
					("onLink", new Action<string>(OpenReference))
				))
			);
		}

		private string HeaderTitle
			=> _step switch {
				Step.Verification => "@localizations/auth.verification.heading",
				Step.Register => "@localizations/auth.heading.register",
				Step.Server when _next == Step.Register => "@localizations/auth.heading.register",
				_ => Title
			};

		private string Subtitle
			=> _step switch {
				Step.Server => "auth.server.subtitle",
				Step.Register => "auth.register.subtitle",
				Step.SignIn => "auth.signin.subtitle",
				Step.Verification => "auth.verification.subtitle",
				_ => null
			};

		/// <summary>
		/// The line under the title. The account steps name the server they sign in to instead of repeating it on a
		/// line of its own above the fields.
		/// </summary>
		private UiNode SubtitleText() {
			// The dialog asks for a method first: the question takes the place of the sentence about the code.
			if (_step == Step.Verification)
				return Ui.Text(
					Picked
						? "@localizations/auth.verification.subtitle"
						: "@localizations/auth.verification.choose",
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/text-muted"),
						("width", "80%"),
						("align", "middle-center")
					)
				);

			var key = Subtitle;

			if (key == null)
				return Ui.Spacer();

			var address = _server?.GetAddress();
			var props = Ui.Props(
				("style", UiLayout.CAPTION_STYLE),
				("color", "@color/text-muted"),
				("width", "80%"),
				("align", "middle-center")
			);

			if (_step == Step.Server || string.IsNullOrEmpty(address))
				return Ui.Text("@localizations/" + key, props);

			props["lang"] = key;
			props["args"] = new object[] { address };

			return Ui.Text(null, props);
		}

		private UiNode Fields()
			=> _step switch {
				Step.Server => ServerFields(),
				Step.SignIn => SignInFields(),
				Step.Register => RegisterFields(),
				Step.Verification => VerificationFields(),
				_ => Ui.Spacer()
			};

		private UiNode ServerFields()
			=> Ui.Column(
				Ui.Props(
					("gap", "@dimen/gap-md"),
					("width", "fill"),
					("height", "auto")
				),
				Field(
					"@localizations/auth.field.server",
					"@localizations/auth.placeholder.server",
					_address,
					value => _address = value,
					Connect
				)
			);

		private UiNode SignInFields()
			=> Ui.Column(
				Ui.Props(
					("gap", "@dimen/gap-md"),
					("width", "fill"),
					("height", "auto")
				),
				Field(
					"@localizations/auth.field.username",
					"@localizations/auth.placeholder.username",
					_username,
					value => _username = value,
					() => Submit(false)
				),
				Field(
					"@localizations/auth.field.password",
					"@localizations/auth.placeholder.password",
					_password,
					value => _password = value,
					() => Submit(false),
					secret: true
				)
			);

		private UiNode RegisterFields()
			=> Ui.Column(
				Ui.Props(
					("gap", "@dimen/gap-md"),
					("width", "fill"),
					("height", "auto")
				),
				Field(
					"@localizations/auth.field.username",
					"@localizations/auth.placeholder.username",
					_username,
					value => _username = value,
					() => Submit(true)
				),
				Field(
					"@localizations/auth.field.display",
					"@localizations/auth.placeholder.display",
					_display,
					value => _display = value,
					() => Submit(true)
				),
				Field(
					"@localizations/auth.field.email",
					"@localizations/auth.placeholder.email",
					_email,
					value => _email = value,
					() => Submit(true)
				),
				Field(
					"@localizations/auth.field.password",
					"@localizations/auth.placeholder.password",
					_password,
					value => _password = value,
					() => Submit(true),
					secret: true
				),
				Field(
					"@localizations/auth.field.confirmation",
					"@localizations/auth.placeholder.confirmation",
					_confirmation,
					value => _confirmation = value,
					() => Submit(true),
					secret: true
				)
			);

		private UiNode VerificationFields()
			=> Ui.Column(
				Ui.Props(
					("gap", "@dimen/gap-md"),
					("width", "fill"),
					("height", "auto")
				),
				!Picked
					? MethodChooser()
					: Method?.IsPasskey() == true
						? PasskeyFields()
						: VerifyCodeFields()
			);

		/// <summary>Second stage of the dialog when the method is a passkey: there is nothing to type.</summary>
		private UiNode PasskeyFields()
			=> Ui.Column(
				Ui.Props(
					("gap", "@dimen/gap-xxl"),
					("width", "fill"),
					("height", "auto")
				),
				MethodSummary(),
				Ui.Text(
					"@localizations/auth.passkey.hint",
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/text-muted"),
						("width", "fill"),
						("align", "middle-center"),
						("wrap", true)
					)
				)
			);

		/// <summary>Second stage of the dialog: the method that was chosen, then the code it asks for.</summary>
		private UiNode VerifyCodeFields()
			=> Ui.Column(
				Ui.Props(
					("gap", "@dimen/gap-md"),
					("width", "fill"),
					("height", "auto")
				),
				// The sentence of the method is spaced from the field like the notice is from the rest.
				Ui.Column(
					Ui.Props(
						("gap", "@dimen/gap-xxl"),
						("width", "fill"),
						("height", "auto")
					),
					MethodSummary(),
					Field(
						"@localizations/auth.field.code",
						CodePlaceholder,
						_code,
						value => _code = value,
						Verify,
						type: CodeContentType,
						limit: Method?.GetCodeLength() ?? 0
					)
				),
				_sent
					? Ui.Text(
						"@localizations/auth.code_sent",
						Ui.Props(
							("style", UiLayout.CAPTION_STYLE),
							("color", "@color/success"),
							("width", "fill"),
							("align", "middle-center")
						)
					)
					: null
			);

		/// <summary>
		/// The methods the server proposes that this page can carry out: it types a code, or runs a WebAuthn ceremony
		/// when the platform supports one. The others are left out instead of being offered and then failing.
		/// </summary>
		private static VerificationMethod[] Supported(VerificationMethod[] methods) {
			if (methods == null || methods.Length == 0)
				return Array.Empty<VerificationMethod>();

			var supported = new List<VerificationMethod>(methods.Length);

			foreach (var method in methods) {
				if (method == null || !method.IsEnabled())
					continue;

				if (method.IsPasskey()) {
					if (Passkeys.Instance.IsSupported)
						supported.Add(method);

					continue;
				}

				if (!method.UsesCode())
					continue;

				supported.Add(method);
			}

			return supported.ToArray();
		}

		private VerificationMethod Method
			=> _methods.Length > 0 && _methodIndex >= 0 && _methodIndex < _methods.Length
				? _methods[_methodIndex]
				: null;

		/// <summary>True once a method is chosen: with a single one, the dialog goes straight to its code.</summary>
		private bool Picked
			=> _picked || _methods.Length <= 1;

		/// <summary>First stage of the dialog: one entry per method the server proposes, with the words it uses.</summary>
		private UiNode MethodChooser() {
			if (_methods.Length == 0)
				return Ui.Text(
					"@localizations/auth.error.no_method",
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/danger"),
						("wrap", true)
					)
				);

			var entries = new List<UiNode>(_methods.Length);

			for (var i = 0; i < _methods.Length; i++)
				entries.Add(MethodEntry(i, _methods[i]));

			return Ui.Column(
				Ui.Props(
					("gap", "@dimen/gap"),
					("width", "fill"),
					("height", "auto")
				),
				entries.ToArray()
			);
		}

		/// <summary>A card of the list: its title and what it needs, with the arrow of the site at the end.</summary>
		private UiNode MethodEntry(int index, VerificationMethod method) {
			var description = method.GetDescription();
			var parts = new List<UiNode>(2) {
				Ui.Text(
					method.GetTitle(),
					Ui.Props(
						("style", UiLayout.TITLE_STYLE),
						("size", "@number/size-action"),
						("width", "fill"),
						("align", "middle-left")
					)
				)
			};

			if (!string.IsNullOrEmpty(description))
				parts.Add(Ui.Text(
					description,
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/text-muted"),
						("width", "fill"),
						("align", "middle-left"),
						("wrap", true)
					)
				));

			return Ui.Button(
				Ui.Props(
					("style", UiLayout.ITEM_STYLE),
					("ppu", "@number/ppu-sm"),
					("width", "fill"),
					("height", "auto"),
					("padding", "@dimen/edge-list"),
					("gap", "@dimen/gap-sm"),
					("content-stack", true),
					("align", "middle-left"),
					("icon-right", "icons/right.png"),
					("icon-size", "@number/size-icon-input"),
					("icon-inset", "@dimen/padding-md"),
					("onPress", new Action(() => SelectMethod(index))),
					("disabled", _busy)
				),
				parts.ToArray()
			);
		}

		/// <summary>What the field shows before anything is typed: as many zeros as the code holds characters.</summary>
		private string CodePlaceholder
			=> new('0', Mathf.Max(1, Method?.GetCodeLength() ?? 6));

		/// <summary>
		/// A numeric code only takes digits, anything else is typed as is. <c>integer</c> rather than <c>pin</c>:
		/// TMP renders a pin field as a password, and a code has to stay readable.
		/// </summary>
		private string CodeContentType
			=> Method?.GetCharset() is { } charset && charset != "numeric"
				? null
				: "integer";

		/// <summary>The line the site shows once a method is picked: its name, then what it asks for.</summary>
		private UiNode MethodSummary() {
			var method = Method;

			if (method == null)
				return null;

			var description = method.GetDescription();

			return Ui.Text(
				string.IsNullOrEmpty(description)
					? method.GetTitle()
					: $"{method.GetTitle()} — {description}",
				Ui.Props(
					("style", UiLayout.CAPTION_STYLE),
					("color", "@color/text-muted"),
					("width", "fill"),
					("align", "middle-center"),
					("wrap", true)
				)
			);
		}

		private void SelectMethod(int index) {
			if (_busy || index < 0 || index >= _methods.Length)
				return;

			_methodIndex = index;
			_picked = true;
			_code = string.Empty;
			_error = null;
			_sent = false;

			Refresh();
		}

		/// <summary>Asks the server to send a code with the current method, when it says it can.</summary>
		private UiNode ResendCode() {
			if (_step != Step.Verification || !Picked || Method?.CanSend() != true)
				return null;

			return Ui.Button(
				_sending
					? "@localizations/auth.action.resending"
					: "@localizations/auth.action.resend",
				SendCodeRequest,
				Ui.Props(
					("style", UiLayout.GHOST_STYLE),
					("ppu", "@number/ppu-sm"),
					("size", "@number/size-subtitle"),
					("width", "auto"),
					("disabled", _busy || _sending)
				)
			);
		}

		/// <summary>
		/// Resending only touches its own button: the code being typed stays where it is, unlike a verification which
		/// locks the whole form.
		/// </summary>
		private void SendCodeRequest() {
			if (_busy || _sending || _server == null || Method?.CanSend() != true)
				return;

			_sending = true;
			_error = null;
			Begin();
			Refresh();

			SendCodeAsync(Method.type, _pendingSource.Token).Forget();
		}

		private async UniTaskVoid SendCodeAsync(string type, CancellationToken token) {
			var result = await Unsafe(
				Main.Instance.Network
					.SendVerificationCode(type, _server.GetAddress())
					.AttachExternalCancellation(token)
			);

			if (token.IsCancellationRequested)
				return;

			_sending = false;

			if (result == null || !result.IsSuccess()) {
				Fail("@localizations/auth.error.send_failed");
				return;
			}

			_sent = true;
			_error = null;

			Refresh();
		}

		/// <summary>
		/// Caption above the field, then the field itself: the site labels every input. The field uses the surface of
		/// the search bars of the other documents; its action sits inside it, at the end, and only shows once it
		/// holds something.
		/// </summary>
		private UiNode Field(
			string label,
			string placeholder,
			string value,
			Action<string> changed,
			Action submit,
			bool secret = false,
			string type = null,
			int limit = 0
		) {
			var props = Ui.Props(
				("style", UiLayout.SEARCH_CONTROL_STYLE),
				("placeholder", placeholder),
				("value", value ?? string.Empty),
				("width", "fill"),
				("padding", "@dimen/edge-list"),
				("onChanged", changed),
				("onSubmit", submit),
				("action", "icons/success.png"),
				("onAction", submit),
				("action-size", "@number/size-icon-input"),
				("disabled", _busy)
			);

			if (secret)
				props["type"] = "password";
			else if (type != null)
				props["type"] = type;

			if (limit > 0)
				props["limit"] = limit;

			return Ui.Column(
				Ui.Props(("gap", "@dimen/padding-sm"), ("width", "fill"), ("height", "auto")),
				Ui.Text(label, Ui.Props(
					("style", UiLayout.CAPTION_STYLE),
					("color", "@color/text-muted")
				)),
				Ui.Element("input", props, null)
			);
		}

		/// <summary>Error of the last attempt, between the header and the fields; the gap of the modal spaces it.</summary>
		private UiNode Notice()
			=> _error == null
				? null
				: Ui.Text(_error, Ui.Props(
					("style", UiLayout.CAPTION_STYLE),
					("color", "@color/danger"),
					("wrap", true)
				));

		private UiNode Actions()
			=> _step switch {
				Step.Verification when !Picked => null,
				Step.Verification => VerifyActions(),
				_ => Ui.Column(
					Ui.Props(
						("gap", "@dimen/gap-md"),
						("width", "fill"),
						("height", "auto")
					),
					PrimaryAction(),
					LinkText()
				)
			};

		/// <summary>
		/// The passkey sign-in, above the fields it replaces, with the line that separates it from them. It only shows
		/// when the server advertises the feature and the platform can run the ceremony.
		/// </summary>
		private UiNode PasskeySection() {
			if (_step != Step.SignIn || !_passkeySupported || !Passkeys.Instance.IsSupported)
				return null;

			return Ui.Column(
				Ui.Props(
					("width", "fill"),
					("height", "auto"),
					("gap", "@dimen/gap-md")
				),
				PasskeyAction(),
				Ui.Row(
					Ui.Props(
						("width", "fill"),
						("height", "auto"),
						("align", "middle-center"),
						("gap", 0),
						("padding", "0,@dimen/padding-md,0,0")
					),
					Ui.Row(
						Ui.Props(
							("width", "80%"),
							("height", "auto"),
							("align", "middle-center"),
							("gap", 0)
						),
						UiLayout.Divider("@color/divider-muted")
					)
				)
			);
		}

		/// <summary>
		/// Signs in with a passkey instead of a password: the server hands out the options, the authenticator asserts
		/// them and the assertion opens the session.
		/// </summary>
		private UiNode PasskeyAction()
			=> Ui.Button(
				"@localizations/auth.action.passkey",
				SignInWithPasskey,
				Ui.Props(
					("style", UiLayout.GHOST_STYLE),
					("ppu", "@number/ppu-sm"),
					("size", "@number/size-subtitle"),
					("width", "fill"),
					("disabled", _busy)
				)
			);

		/// <summary>
		/// The pair of actions of the dialog, 80% of the card like the other steps: <c>Resend</c> keeps its own
		/// width, the code action takes the rest of the row.
		/// </summary>
		private UiNode VerifyActions()
			=> Ui.Row(
				Ui.Props(
					("width", "fill"),
					("height", "auto"),
					("align", "middle-center"),
					("gap", 0)
				),
				Ui.Row(
					Ui.Props(
						("width", "80%"),
						("height", "auto"),
						("align", "middle-center"),
						("gap", "@dimen/gap")
					),
					ResendCode(),
					PrimaryAction(fill: true)
				)
			);

		/// <summary>
		/// Action of the step, 80% of the modal and centred. While a request runs it reports it (<c>Connexion...</c>)
		/// and turns into a cancel on hover.
		/// </summary>
		private UiNode PrimaryAction(bool fill = false)
			=> _step == Step.Verification && !Picked
				? null
				: Ui.Row(
					Ui.Props(
						("width", "fill"),
						("height", "auto"),
						("align", "middle-center"),
						("gap", 0)
					),
					Ui.Button(
						PrimaryActionLabel,
						Advance,
						Action(fill)
					)
				);

		/// <summary>
		/// What the action says while it runs: the step it works on. The cancel on hover only belongs to the server
		/// check, the only one a click can drop without losing what was typed.
		/// </summary>
		private string PrimaryActionLabel
			=> !_busy
				? PrimaryLabel
				: _step == Step.Server && _hoverAction
					? "@localizations/auth.action.cancel"
					: BusyLabel;

		private string BusyLabel
			=> _step switch {
				Step.Server => "@localizations/auth.action.connecting",
				Step.SignIn => "@localizations/auth.action.signing_in",
				Step.Register => "@localizations/auth.action.registering",
				Step.Verification when Method?.IsPasskey() == true => "@localizations/auth.action.approving",
				Step.Verification => "@localizations/auth.action.verifying",
				_ => PrimaryLabel
			};

		private string PrimaryLabel
			=> _step switch {
				Step.Server => "@localizations/auth.action.continue",
				Step.SignIn => "@localizations/auth.action.signin",
				Step.Register => "@localizations/auth.action.register",
				Step.Verification when Method?.IsPasskey() == true => "@localizations/auth.action.approve_passkey",
				Step.Verification => "@localizations/auth.action.verify",
				_ => null
			};

		private void Advance() {
			if (_busy) {
				// Only the server check can be dropped: the others would lose what was just typed into them.
				if (_step == Step.Server)
					Cancel();

				return;
			}

				switch (_step) {
				case Step.Server:
					Connect();
					break;
				case Step.SignIn:
					Submit(false);
					break;
				case Step.Register:
					Submit(true);
					break;
				case Step.Verification:
					if (Method?.IsPasskey() == true)
						Approve();
					else
						Verify();

					break;
			}
		}

		private void Hover(bool inside) {
			if (!_busy || _step != Step.Server || _hoverAction == inside)
				return;

			_hoverAction = inside;

			// The label is swapped in place: rendering the page again would rebuild the button under the pointer,
			// which sends the exit of the old one after the enter of the new one and loses the state.
			if (_primaryLabel)
				_primaryLabel.text = LanguageManager.Get(_hoverAction ? "auth.action.cancel" : "auth.action.connecting");
		}

		/// <summary>Keeps the label of the primary action, so its hover can be swapped without a render.</summary>
		private void AttachPrimary(GameObject button) {
			_primaryLabel = button && button.transform.Find("face/label") is { } label
				? label.GetComponent<TextMeshProUGUI>()
				: null;
		}

		private UiProps Action(bool fill = false)
			=> Ui.Props(
				("style", UiLayout.GHOST_STYLE),
				("ppu", "@number/ppu-sm"),
				("size", "@number/size-action"),
				("width", fill ? "fill" : "80%"),
				("attach", new Action<GameObject>(AttachPrimary)),
				("onEnter", new Action(() => Hover(true))),
				("onExit", new Action(() => Hover(false)))
			);

		/// <summary>
		/// The other step of the pair, as the site writes it: a sentence whose last words are the link, under the
		/// primary action.
		/// </summary>
		private UiNode LinkText() {
			var key = _step switch {
				Step.Server => _next == Step.Register ? "auth.link.signin" : "auth.link.register",
				Step.SignIn => "auth.link.register",
				Step.Register => "auth.link.signin",
				_ => null
			};

			return key == null
				? Ui.Spacer()
				: Ui.Text(
					"@localizations/" + key,
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/text-muted"),
						("width", "fill"),
						("align", "middle-center"),
						("wrap", true),
						("rich", true),
						("link-hover", "@color/text"),
						("onLink", new Action<string>(OpenDoc))
					)
				);
		}

		/// <summary>
		/// Opens the document a link points at. The steps are links of the same sentences, so they go through the
		/// same handler; the documents are read from the server when one answered, from the reference otherwise.
		/// </summary>
		private void OpenDoc(string link) {
			if (string.IsNullOrEmpty(link))
				return;

			switch (link) {
				case "signin":
					Choose(Step.SignIn);
					return;
				case "register":
					Choose(Step.Register);
					return;
			}

			if (_docKey == link)
				return;

			_docSource?.Cancel();
			_docSource?.Dispose();
			_docSource = new CancellationTokenSource();

			_docKey = link;
			_docBody = null;
			_docError = null;
			_docLoading = true;
			_error = null;
			_sent = false;

			Refresh();
			LoadDocAsync(DocAddress(link), _docSource.Token).Forget();
		}

		private void CloseDoc() {
			_docSource?.Cancel();
			_docSource?.Dispose();
			_docSource = null;

			_docKey = null;
			_docBody = null;
			_docError = null;
			_docLoading = false;
			_error = null;

			Refresh();
		}

		/// <summary>
		/// Opens a link held by a document: the documents of the node swap in place, an address opens in the
		/// browser.
		/// </summary>
		private void OpenReference(string link) {
			if (string.IsNullOrEmpty(link))
				return;

			if (link.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
				|| link.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
				Application.OpenURL(link);
				return;
			}

			var key = link.StartsWith("./") ? link[2..] : link;
			var hash = key.IndexOf('#');

			if (hash >= 0)
				key = key[..hash];

			if (key.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
				key = key[..^3];

			switch (key) {
				case "terms":
				case "privacy":
				case "rules":
					OpenDoc(key);
					break;
			}
		}

		private const string REFERENCE_DOCUMENTS = "https://raw.githubusercontent.com/AtelierVR/node/refs/heads/development/public/";

		/// <summary>
		/// Where the document lives: the endpoint the server advertises (absolute or relative to its address), or the
		/// reference repository when no server answered or the server does not publish it.
		/// </summary>
		private string DocAddress(string link) {
			var endpoints = _server?.Endpoints;
			var path = link switch {
				"terms" => endpoints?.Terms ?? endpoints?.Rules,
				"privacy" => endpoints?.Privacy,
				"rules" => endpoints?.Rules,
				_ => null
			};

			if (string.IsNullOrEmpty(path))
				return REFERENCE_DOCUMENTS + link + ".md";

			if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
				return path;

			var address = _server?.Address ?? _address;

			return $"https://{address}{(path.StartsWith("/") ? path : "/" + path)}";
		}

		private async UniTaskVoid LoadDocAsync(string url, CancellationToken token) {
			string body = null;

			try {
				using var request = UnityWebRequest.Get(url);
				request.timeout = 10;

				await request.SendWebRequest();

				if (token.IsCancellationRequested)
					return;

				if (request.result == UnityWebRequest.Result.Success)
					body = request.downloadHandler?.text;
				else
					Logger.LogDebug($"Auth: {url} answered {request.responseCode}.");
			} catch (Exception exception) {
				Logger.LogDebug($"Auth: {url} could not be read: {exception.Message}");
			}

			if (token.IsCancellationRequested)
				return;

			_docLoading = false;
			_docBody = body;
			_docError = string.IsNullOrEmpty(body)
				? "@localizations/auth.doc.error"
				: null;

			Refresh();
		}

		private void Switch(Step step) {
			_pendingSource?.Cancel();
			_pendingSource?.Dispose();
			_pendingSource = null;

			_busy = false;
			_hoverAction = false;
			_error = null;
			_step = step;

			if (step != Step.Verification) {
				_methods = Array.Empty<VerificationMethod>();
				_methodIndex = 0;
				_picked = false;
				_sent = false;
					_sending = false;
			}

			if (step != Step.Server)
				_next = step;

			Refresh();
		}

		/// <summary>
		/// Takes a step from a link. Signing in and registering share the first step, the server address, so the
		/// choice is only remembered there and the second step opens once a server answered.
		/// </summary>
		private void Choose(Step step) {
			_next = step;

			if (_server != null) {
				Switch(step);
				return;
			}

			Switch(Step.Server);
		}

		/// <summary>
		/// Reads the server the identifier may carry (<c>user@server</c>), checks the address answers, and keeps
		/// the answer: the account fields are then shown against a server that is known to exist.
		/// </summary>
		private void Connect() {
			if (_busy)
				return;

			_busy = true;
			_error = null;
			_hoverAction = false;
			Begin();
			Refresh();

			ConnectAsync(_pendingSource.Token).Forget();
		}

		private void Begin() {
			_pendingSource?.Cancel();
			_pendingSource?.Dispose();
			_pendingSource = new CancellationTokenSource();
		}

		/// <summary>Drops the request in flight and gives the form back to the user.</summary>
		private void Cancel() {
			_pendingSource?.Cancel();
			_pendingSource?.Dispose();
			_pendingSource = null;

			_busy = false;
			_hoverAction = false;
			_error = null;

			Refresh();
		}

		private async UniTaskVoid ConnectAsync(CancellationToken token) {
			var server = await ConnectToAddress(token);

			if (server == null)
				return;

			_server = server;
			_step = _next;

			Succeed();
			LoadConfig(server).Forget();
		}

		/// <summary>
		/// Reads what the server advertises about itself: the config answer tells whether a passkey can open a
		/// session, and the passkey sign-in is only offered when it does.
		/// </summary>
		private async UniTaskVoid LoadConfig(IServer server) {
			_configSource?.Cancel();
			_configSource?.Dispose();
			_configSource = new CancellationTokenSource();

			var token = _configSource.Token;
			var supported = await PasskeySupport(server, token);

			if (token.IsCancellationRequested)
				return;

			_passkeySupported = supported;
			Refresh();
		}

		private async UniTask<bool> PasskeySupport(IServer server, CancellationToken token) {
			var path = server?.Endpoints?.Config;

			if (string.IsNullOrEmpty(path))
				return false;

			var address = server.Address;
			var url = path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
			          || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
				? path
				: $"https://{address}{(path.StartsWith("/") ? path : "/" + path)}";

			try {
				using var request = UnityWebRequest.Get(url);
				request.timeout = 10;

				await request.SendWebRequest();

				if (token.IsCancellationRequested)
					return false;

				if (request.result != UnityWebRequest.Result.Success)
					return false;

				var document = JObject.Parse(request.downloadHandler.text);
				var config = document["data"] as JObject ?? document;

				return config.Value<bool?>("support_passkey")
				       ?? document.Value<bool?>("support_passkey")
				       ?? false;
			} catch (Exception exception) {
				Logger.LogDebug($"Auth: {url} could not be read: {exception.Message}");
				return false;
			}
		}

		/// <summary>
		/// Reads the address of the form, checks it answers and returns the server. <c>null</c> comes with the page
		/// already reporting why, so both the continue action and the account forms can rely on it.
		/// </summary>
		private async UniTask<IServer> ConnectToAddress(CancellationToken token) {
			var address = (_address ?? string.Empty).Trim();

			if (address.Length == 0) {
				Fail("@localizations/auth.error.server_required");
				return null;
			}

			var at = address.LastIndexOf('@');

			if (at > 0 && at < address.Length - 1) {
				_username = address[..at];
				address = address[(at + 1)..];
			}

			address = Normalize(address);

			var servers = Main.ServerAPI;

			if (servers == null) {
				Fail("@localizations/auth.error.unavailable");
				return null;
			}

			try {
				var server = await Unsafe(servers.Fetch(address).AttachExternalCancellation(token));

				if (token.IsCancellationRequested)
					return null;

				if (server == null) {
					Fail("@localizations/auth.error.unreachable");
					return null;
				}

				_address = address;

				return server;
			} catch (Exception exception) {
				Logger.LogDebug($"Auth: {address} is not reachable: {exception.Message}");

				if (!token.IsCancellationRequested)
					Fail("@localizations/auth.error.unreachable");

				return null;
			}
		}

		private void Submit(bool register) {
			if (_busy || _server == null)
				return;

			_busy = true;
			_error = null;
			_hoverAction = false;
			Begin();
			Refresh();

			SubmitAsync(register, _pendingSource.Token).Forget();
		}

		private async UniTaskVoid SubmitAsync(bool register, CancellationToken token) {
			if (string.IsNullOrEmpty(_username)) {
				Fail("@localizations/auth.error.username_required");
				return;
			}

			if (string.IsNullOrEmpty(_password)) {
				Fail("@localizations/auth.error.password_required");
				return;
			}

			if (register) {
				if (string.IsNullOrEmpty(_display))
					_display = _username;

				if (_password != _confirmation) {
					Fail("@localizations/auth.error.confirmation_mismatch");
					return;
				}

				var form = new RegisterRequest()
					.SetUsername(_username)
					.SetDisplay(_display)
					.SetPassword(_password)
					.SetEmail(_email)
					.SetPublicKey(Crypto.CompressPublicKey(Crypto.GetKeys()));

				var registered = await Unsafe(Main.Instance.Network.Register(form, _server.GetAddress()).AttachExternalCancellation(token));

				if (token.IsCancellationRequested)
					return;

				if (registered == null || registered.IsError()) {
					Fail(registered?.GetError());
					return;
				}

				OnSession(registered);
				return;
			}

			var request = new LoginRequest();
			request.SetIdentifier(_username);
			request.SetPassword(_password);
			request.SetPublicKey(Crypto.CompressPublicKey(Crypto.GetKeys()));

			var login = await Unsafe(Main.Instance.Network.Login(request, _server.GetAddress()).AttachExternalCancellation(token));

			if (token.IsCancellationRequested)
				return;

			if (login == null) {
				Fail("@localizations/auth.error.unreachable");
				return;
			}

			if (login.IsVerificationRequired()) {
				_pending = request;
				_code = string.Empty;
				_error = null;
				_sent = false;
				_busy = false;
				_step = Step.Verification;

				// The server says which factors it accepts: the page keeps those it can carry out and shows the
				// first one, instead of assuming a code over e-mail.
				_methods = Supported(login.Verification?.Methods);
				_methodIndex = 0;
				_picked = _methods.Length <= 1;
				_sent = false;

				Refresh();
				return;
			}

			if (login.IsError()) {
				Fail(login.GetError());
				return;
			}

			OnSession(login);
		}

		private void Verify() {
			if (_busy || _sending || _pending == null)
				return;

			if (string.IsNullOrEmpty(_code)) {
				Fail("@localizations/auth.error.code_required");
				return;
			}

			_busy = true;
			_error = null;
			_hoverAction = false;
			Begin();
			Refresh();

			VerifyAsync(_pendingSource.Token).Forget();
		}

		private async UniTaskVoid VerifyAsync(CancellationToken token) {
			_pending.SetFactorCode(_code);

			var login = await Unsafe(Main.Instance.Network.Login(_pending, _server.GetAddress()).AttachExternalCancellation(token));

			if (token.IsCancellationRequested)
				return;

			if (login == null) {
				Fail("@localizations/auth.error.unreachable");
				return;
			}

			if (login.IsError()) {
				Fail(login.GetError());
				return;
			}

			OnSession(login);
		}

		/// <summary>
		/// Second stage of the dialog when the server proposes a passkey: the ceremony proves the factor and its
		/// assertion opens the session, so nothing is typed.
		/// </summary>
		private void Approve() {
			if (_busy || _pending == null)
				return;

			if (!Passkeys.Instance.IsSupported) {
				Fail("@localizations/auth.error.passkey_unavailable");
				return;
			}

			_busy = true;
			_error = null;
			_hoverAction = false;
			Begin();
			Refresh();

			ApproveAsync(_pendingSource.Token).Forget();
		}

		private async UniTaskVoid ApproveAsync(CancellationToken token) {
			var login = await PasskeySession(_username, token);

			if (token.IsCancellationRequested || login == null)
				return;

			if (login.IsError()) {
				Fail(login.GetError());
				return;
			}

			OnSession(login);
		}

		/// <summary>Signs in with a passkey instead of the credentials: the ceremony replaces the password.</summary>
		private void SignInWithPasskey() {
			if (_busy || _server == null)
				return;

			if (!Passkeys.Instance.IsSupported) {
				Fail("@localizations/auth.error.passkey_unavailable");
				return;
			}

			_busy = true;
			_error = null;
			_hoverAction = false;
			Begin();
			Refresh();

			SignInWithPasskeyAsync(_pendingSource.Token).Forget();
		}

		private async UniTaskVoid SignInWithPasskeyAsync(CancellationToken token) {
			var login = await PasskeySession(_username, token);

			if (token.IsCancellationRequested || login == null)
				return;

			if (login.IsError()) {
				Fail(login.GetError());
				return;
			}

			OnSession(login);
		}

		/// <summary>
		/// Runs the ceremony and replays it to the server: the options are asked for the account being signed in,
		/// the authenticator asserts them, and the assertion opens the session. <c>null</c> comes with the page
		/// already reporting why.
		/// </summary>
		private async UniTask<LoginResponse> PasskeySession(string identifier, CancellationToken token) {
			var ceremony = await Unsafe(
				Main.Instance.Network
					.PasskeyOptions(_server.GetAddress(), identifier, token)
					.AttachExternalCancellation(token)
			);

			if (token.IsCancellationRequested)
				return null;

			if (ceremony == null || !ceremony.IsValid()) {
				Fail("@localizations/auth.error.passkey_unavailable");
				return null;
			}

			string assertion;

			try {
				assertion = await Passkeys.Instance.Authenticate(ceremony.OptionsJson, token);
			} catch (Exception exception) {
				if (token.IsCancellationRequested)
					return null;

				Logger.LogDebug($"Auth: passkey ceremony failed: {exception.Message}");
				Fail("@localizations/auth.error.passkey_failed");

				return null;
			}

			if (token.IsCancellationRequested || string.IsNullOrEmpty(assertion))
				return null;

			var login = await Unsafe(
				Main.Instance.Network
					.PasskeyLogin(_server.GetAddress(), ceremony, assertion, token)
					.AttachExternalCancellation(token)
			);

			if (token.IsCancellationRequested)
				return null;

			if (login == null)
				Fail("@localizations/auth.error.unreachable");

			return login;
		}

		/// <summary>
		/// The session is stored by the network layer: the profile page takes over, opened on the user that just
		/// signed in. Without the argument the page has nothing to show and reports an unknown user.
		/// </summary>
		private void OnSession(LoginResponse login) {
			_pending = null;
			_code = string.Empty;
			_busy = false;
			_error = null;

			var tab = Context?.Tab;

			if (tab == null) {
				Refresh();
				return;
			}

			var user = login?.user;

			if (user == null) {
				Fail("@localizations/auth.error.session");
				return;
			}

			tab.Navigate(UserDocument.GetStaticKey(), ("user", user));
		}

		private void Fail(string message) {
			_busy = false;
			_error = string.IsNullOrEmpty(message)
				? "@localizations/auth.error.failed"
				: message;
			Refresh();
		}

		private void Succeed() {
			_busy = false;
			_error = null;
			Refresh();
		}

		/// <summary>
		/// Renders the page at the end of the frame: rebuilding it straight from a handler would destroy the widget
		/// that raised it (a field keeps processing its own submit after the callback), and the busy state would
		/// never show because nothing re-renders while a request runs.
		/// </summary>
		private void Refresh() {
			if (_refresh)
				return;

			_refresh = true;
			RefreshAsync().Forget();
		}

		private async UniTaskVoid RefreshAsync() {
			await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);

			_refresh = false;
			Invalidate();
		}

		/// <summary>Address as typed, without the scheme, the path or a trailing slash.</summary>
		private static string Normalize(string address) {
			var value = address.Trim();

			if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
				value = value[8..];
			else if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
				value = value[7..];

			var slash = value.IndexOf('/');

			if (slash >= 0)
				value = value[..slash];

			return value.TrimEnd('/');
		}

		private static async UniTask<T> Unsafe<T>(UniTask<T> task) {
			try {
				return await task;
			} catch (Exception exception) {
				Logger.LogDebug($"Auth: {exception.Message}");
				return default;
			}
		}
	}
}
