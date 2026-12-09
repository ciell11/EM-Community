using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CS2Wire;

internal sealed class CoreBridge
{
	private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	private Assembly _assembly;

	private FieldInfo _loaderTick;

	private FieldInfo _root;

	private FieldInfo _sidebar;

	private FieldInfo _header;

	private MethodInfo _uiHover;

	private PropertyInfo _clubShowsMine;

	private PropertyInfo _cstvShown;

	private FieldInfo _listCard;

	private FieldInfo _pane;

	private FieldInfo _listView;

	private FieldInfo _subject;

	private FieldInfo _senderPhoto;

	private FieldInfo _senderPhotoObject;

	private Type _inbox;

	private Type _roleAward;

	private MethodInfo _watchIds;

	private MethodInfo _readAward;

	private FieldInfo _bodyView;

	private FieldInfo _shownEmail;

	private Type _theme;

	private Type _navigation;

	private float _nextPoll;

	private int _missCount;

	private bool _themeWarned;

	private bool _watchlistWarned;

	private bool _awardsWarned;

	private readonly Dictionary<string, MethodInfo> _colours = new Dictionary<string, MethodInfo>();

	private static object SafeGet(FieldInfo field, object target)
	{
		if (field == null)
		{
			return null;
		}
		try
		{
			return field.GetValue(target);
		}
		catch
		{
			return null;
		}
	}

	internal GameObject SidebarRoot => SafeGet(_sidebar, null) as GameObject;

	internal Transform HeaderTop => SafeGet(_header, null) as Transform;

	internal TMP_Text CareerTitle => HeaderTop?.Find("Texts/Text (TMP)")?.GetComponent<TMP_Text>();

	internal TMP_Text CareerEyebrow => HeaderTop?.Find("Texts/EMEyebrow")?.GetComponent<TMP_Text>();

	internal string CustomPageKey()
	{
		try
		{
			if (_clubShowsMine != null && _clubShowsMine.GetValue(null) is bool cm && cm)
			{
				return "EMClub";
			}
			if (_cstvShown != null && _cstvShown.GetValue(null) is bool cs && cs)
			{
				return "EMCstv";
			}
		}
		catch
		{
		}
		return "";
	}

	internal bool BindHover(Selectable selectable, Action<bool> handler)
	{
		if (selectable == null || handler == null || _uiHover == null)
		{
			return false;
		}
		try
		{
			_uiHover.Invoke(null, new object[2] { selectable, handler });
			return true;
		}
		catch
		{
			return false;
		}
	}

	internal GameObject Pane => SafeGet(_pane, null) as GameObject;

	internal GameObject SenderPhoto
	{
		get
		{
			object obj = SafeGet(_senderPhoto, null);
			if (obj != null)
			{
				return SafeGet(_senderPhotoObject, obj) as GameObject;
			}
			return null;
		}
	}

	internal GameObject ListView => SafeGet(_listView, null) as GameObject;

	internal DataEmail SelectedEmail
	{
		get
		{
			GameObject root = InboxRoot();
			if (root != null && root.activeInHierarchy)
			{
				if (SafeGet(_shownEmail, null) is IntPtr intPtr && intPtr != IntPtr.Zero)
				{
					Il2CppSystem.Collections.Generic.List<DataEmail> emails = DataEmails.Emails;
					if (emails != null)
					{
						for (int i = 0; i < emails.Count; i++)
						{
							DataEmail candidate = emails[i];
							if (candidate != null && ((Il2CppObjectBase)candidate).Pointer == intPtr)
							{
								return candidate;
							}
						}
					}
				}
				return null;
			}
			InboxWindow vanillaInbox = Plugin.VanillaInbox;
			if (vanillaInbox == null || !vanillaInbox.IsShown)
			{
				return null;
			}
			return vanillaInbox._emailView?._email;
		}
	}

	internal GameObject BodyView => SafeGet(_bodyView, null) as GameObject;

	internal void Poll(float now)
	{
		if (now < _nextPoll)
		{
			return;
		}
		try
		{
			if (_loaderTick == null)
			{
				_loaderTick = AppDomain.CurrentDomain.GetAssemblies()
					.Where(a => a.GetName().Name == "EMSkin")
					.Select(a => a.GetType("Loader")?.GetField("_tick", Static))
					.FirstOrDefault(f => f != null);
			}
			Delegate obj = SafeGet(_loaderTick, null) as Delegate;
			Assembly assembly = obj?.Method?.DeclaringType?.Assembly;
			if (assembly?.GetName().Name != "EMSkinCore")
			{
				assembly = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "EMSkinCore");
			}
			if (assembly == null)
			{
				_missCount++;
				_nextPoll = now + (_missCount >= 5 ? 15f : 1f);
			}
			else
			{
				_missCount = 0;
				_nextPoll = now + 2f;
			}
			if (_assembly != assembly)
			{
				_assembly = assembly;
				_inbox = assembly?.GetType("InboxPage") ?? assembly?.GetType("EMSkinCore.InboxPage");
				_root = _inbox?.GetField("_root", Static);
				_listCard = _inbox?.GetField("_listCard", Static);
				_bodyView = _inbox?.GetField("_bodyView", Static);
				_shownEmail = _inbox?.GetField("ShownEmail", Static);
				_pane = _inbox?.GetField("_pane", Static);
				_listView = _inbox?.GetField("_listView", Static);
				_subject = _inbox?.GetField("_subject", Static);
				_senderPhoto = _inbox?.GetField("_photo", Static);
				_senderPhotoObject = _senderPhoto?.FieldType.GetField("Go", Instance);
				_theme = assembly?.GetType("Theme");
				Type type = assembly?.GetType("YearAwards");
				_roleAward = type?.GetNestedType("Winner", BindingFlags.Public | BindingFlags.NonPublic);
				_readAward = type?.GetMethod("Read", Static, null, new Type[1] { typeof(DataEmail) }, null);
				_navigation = assembly?.GetType("Nav");
				_sidebar = assembly?.GetType("Sidebar")?.GetField("_root", Static);
				_header = assembly?.GetType("Header")?.GetField("_top", Static);
				_uiHover = assembly?.GetType("UiClicks")?.GetMethod("OnHover", Static, null, new Type[2] { typeof(Selectable), typeof(Action<bool>) }, null);
				_clubShowsMine = assembly?.GetType("ClubPage")?.GetProperty("ShowsMine", Static);
				_cstvShown = assembly?.GetType("Cstv")?.GetProperty("Shown", Static);
				_watchIds = assembly?.GetType("Watchlist")?.GetMethod("Ids", Static);
				_colours.Clear();
				_themeWarned = false;
				_watchlistWarned = false;
				_awardsWarned = false;
				if (_inbox != null)
				{
					Plugin.Logger.LogInfo("EM Community found iamgri UI. Channel navigation bridge ready.");
				}
			}
		}
		catch (Exception ex)
		{
			_nextPoll = now + 10f;
			Plugin.Logger.LogDebug($"EM Community bridge poll: {ex.GetBaseException().Message}");
		}
	}

	internal Color TextColor(Color fallback)
	{
		TMP_Text text = SafeGet(_subject, null) as TMP_Text;
		if (text == null)
		{
			return fallback;
		}
		return text.color;
	}

	internal GameObject InboxButtonParent()
	{
		GameObject root = InboxRoot();
		if (root == null || !root.activeInHierarchy)
		{
			return null;
		}
		return SafeGet(_listCard, null) as GameObject;
	}

	internal GameObject InboxRoot()
	{
		return SafeGet(_root, null) as GameObject;
	}

	internal Color ThemeColor(string method, Color32 fallback)
	{
		if (!_colours.TryGetValue(method, out MethodInfo mi))
		{
			if (method == "CareerAccent")
			{
				mi = _assembly?.GetType("ButtonSkin")?.GetMethod("get_Accent", Static) ?? _theme?.GetMethod("ThemeAccent", Static);
			}
			else if (method == "ButtonLight")
			{
				mi = _assembly?.GetType("ButtonSkin")?.GetMethod("get_Light", Static) ?? _theme?.GetMethod("get_Amber", Static);
			}
			else
			{
				mi = _theme?.GetMethod(method, Static);
			}
			_colours[method] = mi;
		}
		if (mi != null)
		{
			try
			{
				if (mi.Invoke(null, null) is uint num)
				{
					return new Color32((byte)(num >> 24), (byte)(num >> 16), (byte)(num >> 8), (byte)num);
				}
			}
			catch (Exception ex)
			{
				if (!_themeWarned)
				{
					_themeWarned = true;
					Plugin.Logger.LogWarning($"EM Community theme bridge {method}: {ex.GetBaseException().Message}");
				}
			}
		}
		return fallback;
	}

	internal TMP_FontAsset Font(bool russian)
	{
		return PickFont(russian, wantBold: false) ?? TMP_Settings.defaultFontAsset;
	}

	internal TMP_FontAsset BoldFont(bool russian)
	{
		return PickFont(russian, wantBold: true) ?? Font(russian);
	}

	private TMP_FontAsset PickFont(bool russian, bool wantBold)
	{
		static bool IsBoldName(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			return name.Contains("Bold", StringComparison.OrdinalIgnoreCase)
				|| name.Contains("Semi", StringComparison.OrdinalIgnoreCase)
				|| name.Contains("Medium", StringComparison.OrdinalIgnoreCase)
				|| name.Contains("Heavy", StringComparison.OrdinalIgnoreCase);
		}
		bool MatchesCyrillic(TMP_FontAsset f)
		{
			return (bool)f && (!russian || f.HasCharacter('Я', searchFallbacks: true, tryAddCharacter: false));
		}
		TMP_FontAsset ScanScope(GameObject scope, bool strictWeight)
		{
			if (!scope) return null;
			TMP_Text[] texts = scope.GetComponentsInChildren<TMP_Text>(includeInactive: true);
			if (texts == null) return null;
			for (int i = 0; i < texts.Length; i++)
			{
				TMP_FontAsset cand = texts[i] ? texts[i].font : null;
				if (!MatchesCyrillic(cand)) continue;
				bool isBold = IsBoldName(cand.name);
				if (!strictWeight || isBold == wantBold)
				{
					return cand;
				}
			}
			return null;
		}
		// 1. Strict weight match across iamgri UI scopes (prefers Inter-Regular vs Inter-SemiBold/Bold)
		TMP_FontAsset found = ScanScope(InboxRoot(), strictWeight: true)
			?? ScanScope(SidebarRoot, strictWeight: true)
			?? ScanScope(HeaderTop ? HeaderTop.gameObject : null, strictWeight: true)
			?? ScanScope(MainWindows.Instance ? MainWindows.Instance.gameObject : null, strictWeight: true);
		if (found != null)
		{
			return found;
		}
		// 2. Scan loaded TMP_FontAsset resources (catches Inter-Regular / Inter-SemiBold even before Inbox opens)
		try
		{
			TMP_FontAsset[] allFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
			if (allFonts != null)
			{
				TMP_FontAsset interMatch = null;
				TMP_FontAsset anyMatch = null;
				for (int i = 0; i < allFonts.Length; i++)
				{
					TMP_FontAsset cand = allFonts[i];
					if (!MatchesCyrillic(cand)) continue;
					if (IsBoldName(cand.name) != wantBold) continue;
					if (cand.name != null && cand.name.Contains("Inter", StringComparison.OrdinalIgnoreCase))
					{
						interMatch = cand;
						break;
					}
					anyMatch ??= cand;
				}
				if (interMatch != null) return interMatch;
				if (anyMatch != null) return anyMatch;
			}
		}
		catch
		{
		}
		// 3. Fallback: any Cyrillic-capable font from UI
		return ScanScope(SidebarRoot, strictWeight: false)
			?? ScanScope(HeaderTop ? HeaderTop.gameObject : null, strictWeight: false)
			?? ScanScope(InboxRoot(), strictWeight: false);
	}

	internal bool CanOpen(CardFigure figure)
	{
		if (figure != null && !string.IsNullOrEmpty(figure.Id))
		{
			if (figure.Kind != "player")
			{
				return Navigation(figure.Kind) != null;
			}
			return true;
		}
		return false;
	}

	internal void Open(CardFigure figure)
	{
		MainWindows instance = MainWindows.Instance;
		if (instance == null || figure == null || string.IsNullOrEmpty(figure.Id))
		{
			return;
		}
		if (figure.Kind == "player")
		{
			DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(figure.Id);
			if (dataPlayer != null)
			{
				MethodInfo method = _navigation?.GetMethod("Player", Static, null, new Type[1] { typeof(DataPlayer) }, null);
				if (method != null)
				{
					try
					{
						method.Invoke(null, new object[1] { dataPlayer });
						return;
					}
					catch (Exception ex)
					{
						Plugin.Logger.LogWarning($"EM Community nav player: {ex.GetBaseException().Message}");
					}
				}
				instance.ClickPlayer(figure.Id);
			}
			return;
		}
		MethodInfo nav = Navigation(figure.Kind);
		if (nav == null)
		{
			return;
		}
		try
		{
			if (figure.Kind == "coach")
			{
				DataStaff dataStaff = DataBase<DataStaffs, DataStaff>.Get(figure.Id);
				if (dataStaff != null)
				{
					nav.Invoke(null, new object[1] { dataStaff });
				}
			}
			else
			{
				nav.Invoke(null, new object[1] { figure.Id });
			}
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning($"EM Community nav {figure.Kind}: {ex.GetBaseException().Message}");
		}
	}

	private MethodInfo Navigation(string kind)
	{
		return kind switch
		{
			"team" => _navigation?.GetMethod("Team", Static, null, new Type[1] { typeof(string) }, null),
			"tournament" => _navigation?.GetMethod("Tournament", Static, null, new Type[1] { typeof(string) }, null),
			"coach" => _navigation?.GetMethod("Staff", Static, null, new Type[1] { typeof(DataStaff) }, null),
			_ => null,
		};
	}

	internal IEnumerable<CareerAward> PublishedAwards(int year)
	{
		if (_roleAward == null || _readAward == null)
		{
			yield break;
		}
		Il2CppSystem.Collections.Generic.List<DataEmail> emails = DataEmails.Emails;
		if (emails == null)
		{
			yield break;
		}
		FieldInfo yearField = _roleAward.GetField("Year", Instance);
		FieldInfo kindField = _roleAward.GetField("Kind", Instance);
		FieldInfo idField = _roleAward.GetField("Id", Instance);
		FieldInfo teamField = _roleAward.GetField("TeamId", Instance);
		FieldInfo mapsField = _roleAward.GetField("Maps", Instance);
		FieldInfo ratingField = _roleAward.GetField("Rating", Instance);
		for (int i = 0; i < emails.Count; i++)
		{
			DataEmail email = emails[i];
			if (email == null || !email.IsIncoming)
			{
				continue;
			}
			int emailYear = email.Date.Year;
			if (emailYear != year + 1 && emailYear != year)
			{
				continue;
			}
			string newsTag = email.Author?.NewsTag;
			if ((newsTag == null || !newsTag.Contains("emskin|yearaward|", StringComparison.Ordinal))
				&& (email.BodyBeforeContent == null || !email.BodyBeforeContent.Contains("emskin-yearaward|", StringComparison.Ordinal))
				&& (email.BodyAfterContent == null || !email.BodyAfterContent.Contains("emskin-yearaward|", StringComparison.Ordinal))
				&& (email.Subject == null || !email.Subject.Contains("emskin-yearaward|", StringComparison.Ordinal)))
			{
				continue;
			}
			object winner;
			try
			{
				winner = _readAward.Invoke(null, new object[1] { email });
			}
			catch (Exception ex)
			{
				if (!_awardsWarned)
				{
					_awardsWarned = true;
					Plugin.Logger.LogWarning($"EM Community year awards bridge: {ex.GetBaseException().Message}");
				}
				yield break;
			}
			if (winner == null)
			{
				continue;
			}
			if (!(SafeGet(yearField, winner) is int awardYear) || awardYear != year)
			{
				continue;
			}
			if (SafeGet(idField, winner) is string id && !string.IsNullOrEmpty(id))
			{
				string kind = SafeGet(kindField, winner)?.ToString();
				if (!string.IsNullOrEmpty(kind))
				{
					string team = (SafeGet(teamField, winner) as string) ?? "";
					int maps = SafeGet(mapsField, winner) is int m ? m : 0;
					float rating = SafeGet(ratingField, winner) is float r ? r : 0f;
					yield return new CareerAward(kind, id, team, awardYear, Plugin.DayOf(email.Date), maps, rating, kind == "Coach");
				}
			}
		}
	}

	internal HashSet<string> Watchlist()
	{
		if (_watchIds == null)
		{
			return new HashSet<string>();
		}
		try
		{
			if (_watchIds.Invoke(null, null) is IEnumerable<string> enumerable)
			{
				return new HashSet<string>(enumerable);
			}
		}
		catch (Exception ex)
		{
			if (!_watchlistWarned)
			{
				_watchlistWarned = true;
				Plugin.Logger.LogWarning($"EM Community watchlist bridge: {ex.GetBaseException().Message}");
			}
		}
		return new HashSet<string>();
	}
}
