using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.CCK.Mods.Events;
using Nox.CCK.Utils;
using Nox.UI.Declarative;
using Nox.UI.Declarative.Layouts;
using Nox.UI.Widgets;
using UnityEngine;

namespace Nox.Users.Runtime.Clients {
	/// <summary>
	/// Tile of the current account: the card of the user when a session is open, the login action otherwise.
	/// It follows the session on its own and re-renders itself when it changes.
	/// </summary>
	public class AccountWidget : IWidgetDocument {
		public static string GetDefaultPath()
			=> "account";

		public static IWidgetGenerator Generator()
			=> new WidgetGenerator(context => new AccountWidget(context));

		private readonly IContext _context;

		private EventSubscription _subscription;
		private UiNode            _root;
		private bool              _loaded;
		private string            _title;
		private string            _banner;
		private string            _thumbnail;

		public AccountWidget(IContext context)
			=> _context = context;

		public void OnEnable() {
			if (_subscription != null)
				return;

			_subscription = Client.Instance?.CoreAPI?.EventAPI?.Subscribe("user_update", OnUserUpdate);
		}

		public void OnDisable()
			=> OnDestroy();

		public void OnDestroy() {
			if (_subscription == null)
				return;

			Client.Instance?.CoreAPI?.EventAPI?.Unsubscribe(_subscription);
			_subscription = null;
		}

		public string Path
			=> GetDefaultPath();

		public Vector2Int Size
			=> Logged
				? new Vector2Int(3, 2)
				: new Vector2Int(2, 2);

		public int Priority
			=> Logged
				? 100
				: 99;

		public INode Root {
			get {
				if (_root != null && !_root.IsDirty)
					return _root;

				_root = Logged ? Card() : Login();
				Load();

				return _root;
			}
		}

		private static bool Logged
			=> Main.Instance.Network.CurrentUser != null;

		private static Identifier GetIdentifier()
			=> Main.Instance.Network.CurrentUser?.Identifier
				?? Identifier.Invalid;

		private void OnUserUpdate(EventData context) {
			_loaded    = false;
			_title     = null;
			_banner    = null;
			_thumbnail = null;

			if (_root != null)
				_root.IsDirty = true;
		}

		private UiNode Login()
			=> UiWidgetCard.Action(
				"icons/login.png",
				OnLogin,
				title: "auth.login.title"
			);

		private UiNode Card() {
			var user = Main.Instance.Network.CurrentUser;
			var title = _title
				?? user?.Display
				?? user?.Username
				?? user?.Identifier.ToString()
				?? string.Empty;

			return UiWidgetCard.Tile(
				UiWidgetCard.Cover(_banner ?? user?.Banner),
				string.IsNullOrEmpty(title)
					? default
					: Language.Literal(title),
				OnUser,
				UiWidgetCard.Cover(
					_thumbnail ?? user?.Thumbnail,
					UiLayout.AVATAR_STYLE
				),
				icon: "icons/person.png"
			);
		}

		private void Load() {
			if (_loaded || !Logged)
				return;

			_loaded = true;
			Fetch().Forget();
		}

		private async UniTask Fetch() {
			var identifier = GetIdentifier();

			if (!identifier.IsValid())
				return;

			IUser user = Main.Instance.Network.CurrentUser;

			if (user == null || !user.Identifier.Equals(identifier))
				user = await Main.Instance.Network.Fetch(identifier);

			if (user == null)
				return;

			_title     = user.Display ?? user.Username ?? identifier.ToString();
			_banner    = user.Banner;
			_thumbnail = user.Thumbnail;

			if (_root != null)
				_root.IsDirty = true;
		}

		private void OnLogin()
			=> _context?.Tab?.Navigate(AuthPage.GetStaticKey());

		private void OnUser()
			=> _context?.Tab?.Navigate(
				UserPage.GetStaticKey(),
				("user", Main.Instance.Network.CurrentUser)
			);
	}
}

