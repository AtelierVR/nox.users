using System;
using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.CCK.Utils;
using Nox.UI.Declarative;
using Nox.UI.Declarative.Layouts;
using Nox.UI.Widgets;
using UnityEngine;

namespace Nox.Users.Runtime.Clients {
	public class UserWidget : IWidgetDocument {
		public static string GetDefaultPath()
			=> "current_user";

		public static IWidgetGenerator Generator()
			=> new WidgetGenerator(context => GetIdentifier().IsValid() ? new UserWidget(context) : null);

		private readonly IContext _context;

		private UiNode _root;
		private bool   _loaded;
		private string _title;
		private string _banner;

		public UserWidget(IContext context)
			=> _context = context;

		public string Path
			=> GetDefaultPath();

		public Vector2Int Size
			=> new(3, 2);

		public int Priority
			=> 100;

		public INode Root {
			get {
				if (_root != null && !_root.IsDirty)
					return _root;

				_root = Build();
				Load();

				return _root;
			}
		}

		private static Identifier GetIdentifier()
			=> Main.Instance.Network.CurrentUser?.Identifier ?? Identifier.Invalid;

		private UiNode Build()
			=> Ui.Button(
				Ui.Props(
					("style", UiLayout.GHOST_STYLE),
					("width", "fill"),
					("height", "fill"),
					("padding", 0),
					("onPress", (Action)OnClick)
				),
				UiWidgetCard.Card(
					string.IsNullOrEmpty(_banner)
						? null
						: Ui.Image(
							_banner,
							Ui.Props(
								("width", "fill"),
								("height", "fill"),
								("raycast", false)
							)
						),
					string.IsNullOrEmpty(_title)
						? new Language("user.not_logged_in")
						: Language.Literal(_title),
					icon: "icons/person.png"
				)
			);

		private void Load() {
			if (_loaded)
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

			_title  = user.Display ?? user.Username ?? identifier.ToString();
			_banner = user.Banner;

			if (_root != null)
				_root.IsDirty = true;
		}

		private void OnClick()
			=> _context?.Tab?.Navigate(UserPage.GetStaticKey(), ("user", Main.Instance.Network.CurrentUser));
	}
}
