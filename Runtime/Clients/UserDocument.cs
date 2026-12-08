using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Nox.CCK.Mods.Events;
using Nox.CCK.Utils;
using Nox.UI.Declarative;
using Nox.UI.Declarative.Layouts;
using Nox.Users.Runtime.Base;
using UnityEngine;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.Users.Runtime.Clients {
	public sealed class UserDocument : UiDocument {
		internal UserDocument(IContext context) : base(context) { }

		public static string GetStaticKey()
			=> "users";

		internal static IDocument Create(IContext context)
		  => context?.Path == GetStaticKey()
			  ? new UserDocument(context).Build()
		   : null;

		public override string Path
			=> GetStaticKey();

		private const float SideWidth = 420f;

		private IContext _context;
		private Dictionary<string, object> _arguments = new();
		private Identifier _identifier;
		private IUser _user;
		private bool _loading;
		private bool _error;
		private bool _hasIdentifier;
		private bool _busy;
		private bool _isFavorite;
		private bool _favoriteKnown;
		private bool _favoriteHover;
		private bool _followHover;
		private bool _subscribed;
		private int _fetchToken;

		private EventSubscription[] _events = Array.Empty<EventSubscription>();

		public override UiNode Render(IContext context) {
			_context = context;
			Subscribe();
			ApplyArguments(context);

			return Ui.Row(
				Ui.Props(
					("gap", "@dimen/gap-xl"),
					("width", "fill"),
					("height", "fill")
				),
				ProfileColumn(),
				AboutColumn()
			);
		}

		#region Lifecycle

		public override void Dispose() {
			Unsubscribe();
			_context = null;
			_arguments = null;
			_user = null;
		}

		private void Subscribe() {
			if (_subscribed)
				return;

			var events = Main.Instance?.CoreAPI?.EventAPI;
			if (events == null)
				return;

			_subscribed = true;

			_events = new[] {
				events.Subscribe("user_changed", OnUserChanged),
				events.Subscribe("user_fetch", OnUserChanged),
				events.Subscribe("user_update", OnUserChanged),
				events.Subscribe("user_relation_changed", OnRelationChanged),
				events.Subscribe("user_presence", OnPresenceChanged)
			};

			Main.Instance?.WatchPresence();
		}

		private void Unsubscribe() {
			var events = Main.Instance?.CoreAPI?.EventAPI;
			var watched = _subscribed;

			foreach (var subscription in _events)
				events.Unsubscribe(subscription);

			if (watched)
				Main.Instance?.UnwatchPresence();

			_events = Array.Empty<EventSubscription>();
			_subscribed = false;
		}

		private void ApplyArguments(IContext context) {
			var arguments = context.Arguments;

			if (ReferenceEquals(_arguments, arguments))
				return;

			_arguments = arguments;

			Identifier? identifier = null;
			IUser given = null;

			if (context.Has("user"))
				given = context.Get<IUser>("user");
			else if (context.Has("identifier"))
				identifier = context.Get<object>("identifier") switch {
					string raw => Identifier.Parse(raw),
					Identifier parsed => parsed,
					_ => (Identifier?)null
				};
			else if (context.Has("id"))
				identifier = new Identifier("u", context.Get<uint>("id"), null, context.Get<string>("server"));
			if (identifier.HasValue) {
				Reset();

				_identifier = identifier.Value;
				_hasIdentifier = true;
				Fetch();
				return;
			}

			if (given != null) {
				Reset();

				_identifier = given.Identifier;
				_hasIdentifier = true;
				_user = given;

				LoadFavorites().Forget();

				if (_user.Relations == null)
					Fetch();
				return;
			}

			if (_user != null)
				return;

			if (_hasIdentifier) {
				Fetch();
				return;
			}

			_error = true;
		}

		private void Reset() {
			_user = null;
			_error = false;
			_loading = false;
			_favoriteKnown = false;
			_isFavorite = false;
			_followHover = false;
			_favoriteHover = false;
		}

		private static bool Get<T>(object[] arguments, int index, out T value) {
			if (arguments.Length > index && arguments[index] is T typed) {
				value = typed;
				return true;
			}

			value = default;
			return false;
		}

		private void Fetch() {
			var identifier = _identifier;
			var token = ++_fetchToken;

			if (_user == null) {
				_loading = true;
				_error = false;
			}

			Invalidate();
			FetchAsync(identifier, token).Forget();
		}

		private async UniTaskVoid FetchAsync(Identifier identifier, int token) {
			var user = Main.Instance != null ? await Main.Instance.Fetch(identifier) : null;

			if (token != _fetchToken)
				return;

			_loading = false;
			_error = user == null;

			if (user != null)
				_user = user;

			_favoriteKnown = false;
			Invalidate();
			LoadFavorites().Forget();
		}

		private async UniTaskVoid LoadFavorites() {
			var user = _user;
			if (user == null || Main.Instance == null)
				return;

			var favorites = await Main.Instance.GetFavorites();
			var favorite = favorites?.Values != null && Array.Exists(favorites.Values, value => value.Equals(user.Identifier));

			if (_favoriteKnown && favorite == _isFavorite)
				return;

			_isFavorite = favorite;
			_favoriteKnown = true;
			Invalidate();
		}

		#endregion

		#region Events

		private void OnUserChanged(EventData context) {
			if (!context.TryGet(0, out IUser user) || user == null)
				return;

			if (!user.Identifier.Equals(_identifier))
				return;

			_user = user;
			_loading = false;
			_error = false;
			_favoriteKnown = false;
			Invalidate();
			LoadFavorites().Forget();
		}

		private void OnRelationChanged(EventData context) {
			if (!context.TryGet(0, out Identifier identifier))
				return;

			if (!identifier.Equals(_identifier))
				return;

			Fetch();
		}

		private void OnPresenceChanged(EventData context) {
			if (!context.TryGet(0, out Identifier identifier))
				return;

			if (!identifier.Equals(_identifier))
				return;

			if (!context.TryGet(1, out UserStatus status))
				return;

			context.TryGet(2, out string text);
			context.TryGet(3, out string[] locations);

			if (_user is User user)
				user.ApplyPresence(status, text, locations);

			Invalidate();
		}

		#endregion

		#region Layout

		private UiNode ProfileColumn()
			=> this.UseMemo(
				() => {
					var props = UiLayout.FluidSurface();
					props["width"] = SideWidth;
					props["height"] = "fill";
					props["padding"] = 0;
					props["gap"] = 0;
					props["align"] = "top-left";

					return Ui.Column(
						props,
						UiLayout.Profile(
							_user?.Banner,
							_user?.Thumbnail,
							TitleNode(),
							IdentifierNode(),
							Presence(),
							_user == null
						)
					);
				},
				_user,
				_user?.Banner,
				_user?.Thumbnail,
				_user?.Display,
				_user?.Username,
				_user?.Presence?.Status,
				_loading,
				_error
			);

		private UiNode AboutColumn() {
			var boxes = new List<UiNode>(2);

			if (_user != null && HasActions)
				boxes.Add(ActionsBox());

			if (_user != null && !string.IsNullOrEmpty(_user.Bio))
				boxes.Add(BioBox());

			var body = boxes.Count == 0
				? UiLayout.Body()
				: UiLayout.Body(
					Ui.Column(
						Ui.Props(
							("width", "fill"),
							("height", "auto"),
							("gap", "@dimen/gap-lg"),
							("align", "top-left")
						),
						boxes.ToArray()
					)
				);

			return UiLayout.Card(
				1f,
				UiLayout.Header(HeaderTitleNode(), "icons/person.png"),
				body
			);
		}

		private UiNode TitleNode() {
			if (_user == null)
				return Ui.Text(
					StateLabel(),
					Ui.Props(
						("style", UiLayout.TITLE_STYLE),
						("size", 36),
						("align", "middle-center"),
						("width", "fill")
					)
				);

			var node = Ui.Text(
				"@localizations/user.display",
				Ui.Props(
					("style", UiLayout.TITLE_STYLE),
					("size", 36),
					("align", "middle-center"),
					("width", "fill")
				)
			);
			node.Props["args"] = new object[] { Name(_user) };
			return node;
		}

		private UiNode IdentifierNode() {
			if (_user == null)
				return Ui.Text(
					StateLabel(),
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("align", "middle-center"),
						("width", "fill")
					)
				);

			var node = Ui.Text(
				"@localizations/user.identifier",
				Ui.Props(
					("style", UiLayout.CAPTION_STYLE),
					("align", "middle-center"),
					("width", "fill")
				)
			);
			node.Props["args"] = new object[] {
				_user.Identifier.ToString(),
				_user.Id,
				_user.Username,
				_user.Server
			};
			return node;
		}

		private UiNode HeaderTitleNode() {
			var node = Ui.Text(
				_user == null ? StateLabel() : "@localizations/user.about.title",
				Ui.Props(("style", UiLayout.TITLE_STYLE))
			);

			if (_user != null)
				node.Props["args"] = new object[] { Name(_user) };

			return node;
		}

		private string StateLabel()
			=> _loading || (_user == null && !_error)
				? "@localizations/user.loading"
				: "@localizations/user.error";

		private Color? Presence() {
			var presence = _user?.Presence;

			return presence == null
				? (Color?)null
				: presence.Status.ToColor();
		}

		private static string Name(IUser user)
			=> !string.IsNullOrEmpty(user.Display)
				? user.Display
				: user.Username;

		private bool HasActions
			=> CanAct;

		#endregion

		#region Actions

		private bool CanAct
			=> _user != null
				&& Main.Instance?.Current != null
				&& !Main.Instance.Current.Identifier.Equals(_user.Identifier);

		private bool IsFollowing
			=> Relation(Relations?.Out) == UserRelationType.FOLLOW;

		private IUserRelation Relations
			=> _user?.Relations;

		private static UserRelationType Relation(UserRelationType? value)
			=> value ?? UserRelationType.NONE;

		private UiNode ActionsBox() {
			var tiles = new List<UiNode>(4) {
				UiLayout.ActionTile(
					"icons/upload.png",
					"@localizations/user.invite.send",
					OnInviteSend
				),
				UiLayout.ActionTile(
					"icons/download.png",
					"@localizations/user.invite.request",
					OnInviteRequest
				),
				FollowTile()
			};

			if (IsFollowing)
				tiles.Add(FavoriteTile());

			return Ui.Column(
				Ui.Props(
					("style", UiLayout.BOX_STYLE),
					("width", "fill"),
					("height", "auto"),
					("align", "top-left")
				),
				Ui.Text(
					"@localizations/user.about.actions",
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/text-strong")
					)
				),
				Ui.Element(
					"grid",
					Ui.Props(
						("width", "fill"),
						("height", "auto"),
						("gap", "@dimen/gap"),
						("cell", new Vector2(150f, 100f)),
						("align", "upper-center")
					),
					tiles
				)
			);
		}

		private UiNode FollowTile() {
			var incoming = Relations?.In ?? UserRelationType.NONE;

			if (incoming == UserRelationType.REQUEST) {
				return UiLayout.ActionTile(
					"icons/success.png",
					_followHover ? "@localizations/user.follow.refuse" : "@localizations/user.follow.accept",
					OnFollowPressed,
					_busy || Relations == null,
					() => SetFollowHover(true),
					() => SetFollowHover(false)
				);
			}

			switch (Relations?.Out ?? UserRelationType.NONE) {
				case UserRelationType.FOLLOW:
					return UiLayout.ActionTile(
						_followHover ? "icons/cancel.png" : "icons/friend.png",
						_followHover ? "@localizations/user.follow.unfollow" : "@localizations/user.follow.following",
						OnFollowPressed,
						_busy,
						() => SetFollowHover(true),
						() => SetFollowHover(false)
					);
				case UserRelationType.REQUEST:
					return UiLayout.ActionTile(
						_followHover ? "icons/cancel.png" : "icons/person_add.png",
						_followHover ? "@localizations/user.follow.cancel" : "@localizations/user.follow.requested",
						OnFollowPressed,
						_busy,
						() => SetFollowHover(true),
						() => SetFollowHover(false)
					);
				default:
					return UiLayout.ActionTile(
						"icons/person_add.png",
						"@localizations/user.follow.follow",
						OnFollowPressed,
						_busy || Relations == null,
						() => SetFollowHover(true),
						() => SetFollowHover(false)
					);
			}
		}

		private UiNode FavoriteTile() {
			var icon = _favoriteHover
				? _isFavorite ? "icons/bookmark_remove.png" : "icons/bookmark_add.png"
				: _isFavorite ? "icons/bookmark_star.png" : "icons/bookmark.png";

			var label = _favoriteHover
				? _isFavorite ? "@localizations/user.favorite.remove" : "@localizations/user.favorite.add"
				: _isFavorite ? "@localizations/user.favorite.star" : "@localizations/user.favorite.none";

			return UiLayout.ActionTile(
				icon,
				label,
				OnFavoritePressed,
				_busy || !_favoriteKnown,
				() => SetFavoriteHover(true),
				() => SetFavoriteHover(false)
			);
		}

		private void SetFollowHover(bool value) {
			if (_followHover == value)
				return;

			_followHover = value;
			Invalidate();
		}

		private void SetFavoriteHover(bool value) {
			if (_favoriteHover == value)
				return;

			_favoriteHover = value;
			Invalidate();
		}

		private void OnInviteSend()
			=> Logger.LogWarning("Sending an invitation is not implemented yet.", tag: nameof(UserDocument));

		private void OnInviteRequest()
			=> Logger.LogWarning("Requesting an invitation is not implemented yet.", tag: nameof(UserDocument));

		private void OnFollowPressed()
			=> FollowAsync().Forget();

		private async UniTaskVoid FollowAsync() {
			var user = _user;
			if (user == null || _busy || Main.Instance == null)
				return;

			_busy = true;
			Invalidate();

			try {
				var outgoing = Relations?.Out ?? UserRelationType.NONE;
				var isRequest = (Relations?.In ?? UserRelationType.NONE) == UserRelationType.REQUEST;
				var accept = !_followHover;

				var ok = isRequest
					? await Main.Instance.RespondToRequest(user.Identifier, accept)
					: outgoing == UserRelationType.NONE
						? await Main.Instance.Follow(user.Identifier)
						: await Main.Instance.Unfollow(user.Identifier);

				if (ok) {
					var refreshed = await Main.Instance.Fetch(user.Identifier);

					if (refreshed != null && user.Identifier.Equals(_identifier))
						_user = refreshed;
				}

				_followHover = false;
				_favoriteKnown = false;
			} finally {
				_busy = false;
				Invalidate();
			}

			LoadFavorites().Forget();
		}

		private void OnFavoritePressed()
			=> FavoriteAsync().Forget();

		private async UniTaskVoid FavoriteAsync() {
			var user = _user;
			if (user == null || _busy || Main.Instance == null)
				return;

			_busy = true;
			Invalidate();

			try {
				var favorites = _isFavorite
					? await Main.Instance.RemoveFavorite(user.Identifier)
					: await Main.Instance.AddFavorite(user.Identifier);

				_isFavorite = favorites?.Values != null
					&& Array.Exists(favorites.Values, value => value.Equals(user.Identifier));
				_favoriteKnown = true;
				_favoriteHover = false;
			} finally {
				_busy = false;
				Invalidate();
			}
		}

		#endregion

		#region Bio

		private UiNode BioBox()
			=> Ui.Column(
				Ui.Props(
					("style", UiLayout.BOX_STYLE),
					("width", "fill"),
					("height", "auto"),
					("align", "top-left")
				),
				Ui.Text(
					"@localizations/user.about.bio",
					Ui.Props(
						("style", UiLayout.CAPTION_STYLE),
						("color", "@color/text-strong")
					)
				),
				Ui.Element(
					"text",
					Ui.Props(
						("markdown", _user?.Bio),
						("style", UiLayout.BODY_STYLE),
						("width", "fill"),
						("wrap", true)
					),
					(IEnumerable<UiNode>)null
				)
			);

		#endregion
	}
}
