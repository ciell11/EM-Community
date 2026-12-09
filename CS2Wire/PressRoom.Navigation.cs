using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CS2Wire;

internal sealed partial class PressRoom
{
	private sealed record NavRow(RectTransform Rect, Vector2 Position, Vector3 Scale);

	private readonly List<NavRow> _shiftedNavRows = new List<NavRow>();

	private readonly List<Button> _nativeNavButtons = new List<Button>();

	private GameObject _channelsNav;

	private RectTransform _channelsHost;

	private Transform _navSidebar;

	private GameObject _navPulse;

	private TMP_Text _navNumber;

	private TMP_Text _navLabel;

	private RawImage _nativeNavFade;

	private RawImage _nativeNavIcon;

	private RawImage _nativeNavGlow;

	private bool _navHovered;

	private TMP_Text _nativeTitle;

	private TMP_Text _communityTitle;

	private bool _nativeTitleEnabled;

	private TMP_Text _nativeEyebrow;

	private TMP_Text _communityEyebrow;

	private bool _nativeEyebrowEnabled;

	private Texture2D _communityGlyph;

	private Texture2D _communityGlyphGlow;

	private UnityAction _hideFromSidebar;

	private float _nextChannelsMount;

	private float _sidebarGraceUntil;

	private float _navHeight;

	private float _lastHostW;

	private float _lastHostH;

	private Color _idleNavIconColor = new Color32(142, 148, 174, 255);

	private Color _idleNavLabelColor = new Color32(176, 181, 200, 255);

	private string _pageAtOpen = "";

	private string _customPageAtOpen = "";

	private bool _loggedSidebarMount;

	private bool _loggedCanvasMount;

	private bool MountAfterTalk(Transform sidebar, float height)
	{
		Transform anchorNav = sidebar ? (sidebar.Find("Nav-talk") ?? sidebar.Find("Nav-inbox")) : null;
		Transform templateNav = sidebar ? (sidebar.Find("Nav-inbox") ?? anchorNav) : null;
		RectTransform anchorRect = anchorNav ? anchorNav.GetComponent<RectTransform>() : null;
		if (!anchorRect || !templateNav || !templateNav.GetComponent<Button>() || !templateNav.Find("Label") || !templateNav.Find("Badge/T"))
		{
			return false;
		}
		float rowH = Math.Max(36f, anchorRect.rect.height);
		float insertTop = -anchorRect.anchoredPosition.y + rowH;
		float maxTop = insertTop;
		float lastRowH = rowH;
		float bottomLimit = height - 80f;
		bool sampledIdle = false;

		for (int i = 0; i < sidebar.childCount; i++)
		{
			Transform child = sidebar.GetChild(i);
			if (!child || child.name == "EM Community · Nav")
			{
				continue;
			}
			bool isNav = child.name.StartsWith("Nav-", StringComparison.Ordinal);
			bool isCrest = child.name == "Crest";
			if (isNav || isCrest)
			{
				Button btn = child.GetComponent<Button>();
				if ((bool)btn)
				{
					_nativeNavButtons.Add(btn);
				}
			}
			if (isNav && !sampledIdle)
			{
				RawImage act = child.Find("Active")?.GetComponent<RawImage>();
				bool isActiveRow = (bool)act && act.gameObject.activeInHierarchy && act.color.a > 0.04f;
				if (!isActiveRow)
				{
					RawImage ic = child.Find("Icon")?.GetComponent<RawImage>();
					TMP_Text lb = child.Find("Label")?.GetComponent<TMP_Text>();
					if ((bool)ic && ic.color.a > 0.2f)
					{
						_idleNavIconColor = ic.color;
					}
					if ((bool)lb && lb.color.a > 0.2f)
					{
						_idleNavLabelColor = lb.color;
						sampledIdle = true;
					}
				}
			}
			RectTransform rt = child.GetComponent<RectTransform>();
			if (!rt)
			{
				continue;
			}
			// Detect bottom-anchored elements (e.g. Settings) so shifted rows never clip into them
			if (rt.anchorMax.y <= 0.1f && rt.rect.height > 10f && rt.rect.height < 140f)
			{
				float topFromBottom = rt.anchoredPosition.y + rt.rect.height * (1f - rt.pivot.y);
				float candLimit = height - Math.Max(68f, topFromBottom + 14f);
				if (candLimit < bottomLimit && candLimit > insertTop + 120f)
				{
					bottomLimit = candLimit;
				}
			}
			if (rt.anchorMin.y >= 0.99f && rt.anchorMax.y >= 0.99f)
			{
				float top = -rt.anchoredPosition.y;
				bool isGroupHeader = child.name.StartsWith("G", StringComparison.Ordinal) && (bool)child.GetComponent<TMP_Text>();
				if (top >= insertTop - 0.5f && (isNav || isGroupHeader))
				{
					_shiftedNavRows.Add(new NavRow(rt, rt.anchoredPosition, rt.localScale));
					if (top >= maxTop)
					{
						maxTop = top;
						lastRowH = Math.Max(24f, rt.rect.height * rt.localScale.y);
					}
				}
			}
		}

		// Shift rows below Talk cleanly WITHOUT squashing localScale.y and guarantee full bottom clearance
		float maxAllowedTop = Math.Max(insertTop + rowH + 40f, bottomLimit - lastRowH);
		float originalSpan = Math.Max(1f, maxTop - insertTop);
		float availableSpan = Math.Max(1f, maxAllowedTop - (insertTop + rowH));
		float spacingRatio = Math.Clamp(availableSpan / originalSpan, 0.72f, 1f);
		float stepH = (spacingRatio < 0.94f) ? Math.Max(34f, rowH * Math.Max(0.88f, spacingRatio)) : rowH;
		foreach (NavRow row in _shiftedNavRows)
		{
			float offsetFromInsert = -row.Position.y - insertTop;
			float newTop = insertTop + stepH + offsetFromInsert * spacingRatio;
			row.Rect.anchoredPosition = new Vector2(row.Position.x, -newTop);
			row.Rect.localScale = row.Scale;
		}

		_channelsNav = UnityEngine.Object.Instantiate(templateNav.gameObject, sidebar, worldPositionStays: false);
		_channelsNav.name = "EM Community · Nav";
		Transform navT = _channelsNav.transform;
		navT.SetSiblingIndex(anchorNav.GetSiblingIndex() + 1);
		RectTransform navRt = navT.GetComponent<RectTransform>();
		navRt.anchoredPosition = new Vector2(anchorRect.anchoredPosition.x, -insertTop);
		navRt.localScale = anchorRect.localScale;

		_navLabel = navT.Find("Label")?.GetComponent<TMP_Text>();
		_navPulse = navT.Find("Badge")?.gameObject;
		_navNumber = navT.Find("Badge/T")?.GetComponent<TMP_Text>();
		_nativeNavFade = navT.Find("Active")?.GetComponent<RawImage>();
		_nativeNavIcon = navT.Find("Icon")?.GetComponent<RawImage>();
		_nativeNavGlow = navT.Find("Glow")?.GetComponent<RawImage>();

		if ((bool)_nativeNavIcon)
		{
			_nativeNavIcon.texture = CommunityGlyph();
			_nativeNavIcon.gameObject.SetActive(true);
		}
		if ((bool)_nativeNavGlow)
		{
			_nativeNavGlow.texture = CommunityGlyphGlow();
			_nativeNavGlow.gameObject.SetActive(true);
			_nativeNavGlow.color = Color.clear;
		}
		if ((bool)_nativeNavFade)
		{
			_nativeNavFade.gameObject.SetActive(true);
			_nativeNavFade.color = Color.clear;
		}
		if ((bool)_navPulse)
		{
			Place(_navPulse, 166f, 10f, 20f, 20f);
		}

		CanvasGroup cg = _channelsNav.GetComponent<CanvasGroup>();
		if ((bool)cg)
		{
			cg.alpha = 1f;
			cg.blocksRaycasts = true;
			cg.interactable = true;
		}

		Button navBtn = _channelsNav.GetComponent<Button>();
		navBtn.transition = Selectable.Transition.None;
		navBtn.onClick = new Button.ButtonClickedEvent();
		navBtn.onClick.AddListener((UnityAction)(Action)ToggleChannels);
		Plugin.Core.BindHover(navBtn, hovered =>
		{
			_navHovered = hovered;
			RefreshNavBadge();
		});

		_hideFromSidebar = (UnityAction)(Action)HideChannels;
		foreach (Button nativeBtn in _nativeNavButtons)
		{
			if ((bool)nativeBtn)
			{
				nativeBtn.onClick.AddListener(_hideFromSidebar);
			}
		}
		return true;
	}

	private Texture2D CommunityGlyph()
	{
		if ((bool)_communityGlyph)
		{
			return _communityGlyph;
		}
		// Minimalist Lucide-style thin-stroke Paper Plane (Telegram/Channels icon, distinct from Talk bubble)
		const int s = 40;
		Color32[] px = new Color32[s * s];
		for (int y = 0; y < s; y++)
		{
			for (int x = 0; x < s; x++)
			{
				float fx = x + 0.5f;
				float fy = y + 0.5f;
				// Tip (33.5, 33.5), Left wing (6.5, 23.0), Fold (18.5, 19.5), Bottom wing (22.5, 6.5)
				float d1 = SegDist(fx, fy, 33.5f, 33.5f, 6.5f, 23.0f) - 1.15f;
				float d2 = SegDist(fx, fy, 6.5f, 23.0f, 18.5f, 19.5f) - 1.15f;
				float d3 = SegDist(fx, fy, 18.5f, 19.5f, 22.5f, 6.5f) - 1.15f;
				float d4 = SegDist(fx, fy, 22.5f, 6.5f, 33.5f, 33.5f) - 1.15f;
				float d5 = SegDist(fx, fy, 18.5f, 19.5f, 33.0f, 33.0f) - 1.05f;
				float d = Math.Min(Math.Min(d1, d2), Math.Min(Math.Min(d3, d4), d5));
				float a = Mathf.Clamp01(0.55f - d);
				px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
			}
		}
		_communityGlyph = new Texture2D(s, s, TextureFormat.RGBA32, mipChain: false);
		_communityGlyph.wrapMode = TextureWrapMode.Clamp;
		_communityGlyph.filterMode = FilterMode.Bilinear;
		_communityGlyph.SetPixels32(px);
		_communityGlyph.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		_ownedTextures.Add(_communityGlyph);
		return _communityGlyph;
	}

	private Texture2D CommunityGlyphGlow()
	{
		if ((bool)_communityGlyphGlow)
		{
			return _communityGlyphGlow;
		}
		const int s = 40;
		Color32[] px = new Color32[s * s];
		for (int y = 0; y < s; y++)
		{
			for (int x = 0; x < s; x++)
			{
				float dx = (x + 0.5f - 20f) / 18f;
				float dy = (y + 0.5f - 20f) / 18f;
				float r = Mathf.Sqrt(dx * dx + dy * dy);
				float a = Mathf.Clamp01(1f - r);
				a *= a;
				px[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
			}
		}
		_communityGlyphGlow = new Texture2D(s, s, TextureFormat.RGBA32, mipChain: false);
		_communityGlyphGlow.wrapMode = TextureWrapMode.Clamp;
		_communityGlyphGlow.filterMode = FilterMode.Bilinear;
		_communityGlyphGlow.SetPixels32(px);
		_communityGlyphGlow.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		_ownedTextures.Add(_communityGlyphGlow);
		return _communityGlyphGlow;
	}

	private static float SegDist(float px, float py, float ax, float ay, float bx, float by)
	{
		float vx = bx - ax;
		float vy = by - ay;
		float lenSq = vx * vx + vy * vy;
		float t = (lenSq > 0.0001f) ? Math.Clamp(((px - ax) * vx + (py - ay) * vy) / lenSq, 0f, 1f) : 0f;
		float dx = px - (ax + vx * t);
		float dy = py - (ay + vy * t);
		return Mathf.Sqrt(dx * dx + dy * dy);
	}

	private void ShowCommunityTitle()
	{
		// 1. Main large header title ("Сообщество" / "Community")
		TMP_Text nativeTitle = Plugin.Core.CareerTitle;
		if (!nativeTitle && (bool)MainWindows.Instance)
		{
			nativeTitle = MainWindows.Instance.transform.Find("TopMenu/Texts/Text (TMP)")?.GetComponent<TMP_Text>();
		}
		if ((bool)nativeTitle)
		{
			if (!_communityTitle || _nativeTitle != nativeTitle)
			{
				RestoreCareerTitle();
				_nativeTitle = nativeTitle;
				_nativeTitleEnabled = nativeTitle.enabled;
				GameObject clone = UnityEngine.Object.Instantiate(nativeTitle.gameObject, nativeTitle.transform.parent, worldPositionStays: false);
				clone.name = "EM Community · Career title";
				_communityTitle = clone.GetComponent<TMP_Text>();
				_communityTitle.raycastTarget = false;
			}
			_nativeTitle.enabled = false;
			_communityTitle.enabled = true;
			string titleText = Plugin.L("Community", "Сообщество");
			if (_communityTitle.text != titleText)
			{
				_communityTitle.text = titleText;
			}
		}

		// 2. iamgri eyebrow above title ("<CLUB> · <ACTIVE CHANNEL>")
		TMP_Text nativeEyebrow = Plugin.Core.CareerEyebrow;
		if ((bool)nativeEyebrow)
		{
			if (!_communityEyebrow || _nativeEyebrow != nativeEyebrow)
			{
				if ((bool)_nativeEyebrow)
				{
					_nativeEyebrow.enabled = _nativeEyebrowEnabled;
				}
				if ((bool)_communityEyebrow)
				{
					Discard(_communityEyebrow.gameObject);
				}
				_nativeEyebrow = nativeEyebrow;
				_nativeEyebrowEnabled = nativeEyebrow.enabled;
				GameObject cloneEye = UnityEngine.Object.Instantiate(nativeEyebrow.gameObject, nativeEyebrow.transform.parent, worldPositionStays: false);
				cloneEye.name = "EM Community · Career eyebrow";
				_communityEyebrow = cloneEye.GetComponent<TMP_Text>();
				_communityEyebrow.raycastTarget = false;
			}
			_nativeEyebrow.enabled = false;
			_communityEyebrow.enabled = true;
			string clubTag = (Plugin.Engine.ClubName ?? "").ToUpperInvariant();
			string sectionTag = (_selectedChannel == CommunityChannel.All)
				? Plugin.L("COMMUNITY", "СООБЩЕСТВО")
				: ChannelName(_selectedChannel).ToUpperInvariant();
			string eyeText = string.IsNullOrEmpty(clubTag) ? sectionTag : (clubTag + " · " + sectionTag);
			if (_communityEyebrow.text != eyeText)
			{
				_communityEyebrow.text = eyeText;
			}
			_communityEyebrow.color = _eyebrowColor;
		}
	}

	private void RestoreCareerTitle()
	{
		if ((bool)_nativeTitle)
		{
			_nativeTitle.enabled = _nativeTitleEnabled;
		}
		if ((bool)_communityTitle)
		{
			Discard(_communityTitle.gameObject);
		}
		_nativeTitle = null;
		_communityTitle = null;

		if ((bool)_nativeEyebrow)
		{
			_nativeEyebrow.enabled = _nativeEyebrowEnabled;
		}
		if ((bool)_communityEyebrow)
		{
			Discard(_communityEyebrow.gameObject);
		}
		_nativeEyebrow = null;
		_communityEyebrow = null;
	}

	private void SetNativeSelectionVisible(bool visible)
	{
		foreach (Button btn in _nativeNavButtons)
		{
			if (!btn || btn.gameObject.name == "Crest")
			{
				continue;
			}
			Transform active = btn.transform.Find("Active");
			if ((bool)active && active.gameObject.activeSelf != visible)
			{
				active.gameObject.SetActive(visible);
			}
			Transform glow = btn.transform.Find("Glow");
			if ((bool)glow && glow.gameObject.activeSelf != visible)
			{
				glow.gameObject.SetActive(visible);
			}
		}
	}

	internal void TickChannels(float now)
	{
		if (now < _nextChannelsMount)
		{
			return;
		}
		_nextChannelsMount = now + 0.35f;

		GameObject sidebarGo = Plugin.Core.SidebarRoot;
		if ((bool)sidebarGo && !sidebarGo.activeInHierarchy)
		{
			sidebarGo = null;
		}
		Transform sidebar = sidebarGo ? sidebarGo.transform : null;
		MainWindows mainWin = MainWindows.Instance;
		RectTransform host = sidebarGo ? sidebarGo.transform.parent?.GetComponent<RectTransform>() : null;
		if (!host && (bool)mainWin)
		{
			host = mainWin.GetComponentInParent<Canvas>()?.GetComponent<RectTransform>();
		}
		if (!host || !host.gameObject.activeInHierarchy)
		{
			if ((bool)_channelsNav || (bool)_window)
			{
				SuspendChannels();
			}
			_sidebarGraceUntil = 0f;
			return;
		}

		// Give iamgri Sidebar up to 2.5s to build EMSidebar before falling back to floating button
		if (!sidebar && !_channelsNav)
		{
			if (_sidebarGraceUntil <= 0f)
			{
				_sidebarGraceUntil = now + 2.5f;
			}
			if (now < _sidebarGraceUntil)
			{
				return;
			}
		}

		float hostHeight = sidebarGo ? sidebarGo.GetComponent<RectTransform>().rect.height : host.rect.height;
		if (!_channelsNav || _channelsHost != host || _navSidebar != sidebar || Math.Abs(hostHeight - _navHeight) > 2f)
		{
			bool wasOpen = (bool)_window && _window.activeSelf && _channelsHost == host && _navSidebar == sidebar;
			ReleaseNavigation();
			if ((bool)_window)
			{
				Discard(_window);
				_window = null;
			}
			_channelsHost = host;
			_navSidebar = sidebar;
			_navHeight = hostHeight;
			MountNavigation(sidebar, host, hostHeight);
			if (wasOpen)
			{
				OpenChannels();
			}
		}

		if ((bool)_window && _window.activeSelf)
		{
			if (_pageAtOpen != CurrentNativePage() || _customPageAtOpen != Plugin.Core.CustomPageKey())
			{
				HideChannels();
			}
			else if (Math.Abs(host.rect.width - _lastHostW) > 3f || Math.Abs(host.rect.height - _lastHostH) > 3f)
			{
				OpenChannels();
			}
			else
			{
				ShowCommunityTitle();
			}
		}
		RefreshChannelIndex();
		RefreshNavBadge();
	}

	private static string CurrentNativePage()
	{
		if (!MainWindows.Instance)
		{
			return "";
		}
		return MainWindows.Instance.CurrentWindowName.ToString();
	}

	private void MountNavigation(Transform sidebar, RectTransform host, float height)
	{
		ReadTheme();
		if (MountAfterTalk(sidebar, height))
		{
			RefreshNavBadge();
			if (!_loggedSidebarMount)
			{
				_loggedSidebarMount = true;
				Plugin.Logger.LogInfo("EM Community navigation mounted (Career sidebar, below Talk).");
			}
			return;
		}

		// Fallback for vanilla game without iamgri EMSidebar
		float x = 225f;
		float y = 52f;
		Transform parent = host;
		if ((bool)sidebar)
		{
			x = Math.Max(220f, sidebar.GetComponent<RectTransform>().rect.width) + 12f;
			y = 56f;
		}
		_channelsNav = New("EM Community · Nav", parent);
		Place(_channelsNav, x, y, 196f, 36f);
		Image bg = PaintPill(_channelsNav, Color.Lerp(_card, _accent, 0.22f), raycast: true);
		AddPillBorder(_channelsNav.transform, Color.Lerp(_line, _accent, 0.45f));
		Button btn = _channelsNav.AddComponent<Button>();
		btn.targetGraphic = bg;
		btn.onClick.AddListener((UnityAction)(Action)ToggleChannels);

		GameObject iconGo = New("Community icon", _channelsNav.transform);
		Place(iconGo, 12f, 8f, 20f, 20f);
		RawImage iconImg = iconGo.AddComponent<RawImage>();
		iconImg.texture = CommunityGlyph();
		iconImg.color = _accent;
		iconImg.raycastTarget = false;

		_navLabel = Label(_channelsNav.transform, Plugin.L("Community", "Сообщество"), 40f, 0f, 114f, 36f, 14f, Ink, bold: true);
		_navPulse = New("New posts badge", _channelsNav.transform);
		Place(_navPulse, 158f, 8f, 28f, 20f);
		PaintBadge(_navPulse, _accent);
		_navNumber = Label(_navPulse.transform, "", 0f, 0f, 28f, 20f, 11f, BadgeInk(_accent), bold: true, center: true);
		RefreshNavBadge();

		if (!_loggedCanvasMount)
		{
			_loggedCanvasMount = true;
			Plugin.Logger.LogInfo("EM Community navigation mounted (career canvas fallback).");
		}
	}

	private void RefreshNavBadge()
	{
		if (!_navPulse || !_navNumber || !_navLabel)
		{
			return;
		}
		int unread = _channelUnreadCounts[0];
		bool hasUnread = unread > 0;
		if (_navPulse.activeSelf != hasUnread)
		{
			_navPulse.SetActive(hasUnread);
		}
		string text = hasUnread ? BadgeText(unread) : "";
		if (_navNumber.text != text)
		{
			_navNumber.text = text;
		}

		bool active = (bool)_window && _window.activeSelf;
		if ((bool)_nativeNavFade)
		{
			_accent = Plugin.Core.ThemeColor("CareerAccent", _accent);
			Image badgeBg = _navPulse.GetComponent<Image>();
			if ((bool)badgeBg)
			{
				badgeBg.color = _accent;
			}
			_navNumber.color = BadgeInk(_accent);
			RectTransform badgeRt = _navPulse.GetComponent<RectTransform>();
			float badgeW = Math.Max(20f, 12f + text.Length * 7f);
			if (Math.Abs(badgeRt.rect.width - badgeW) > 0.5f)
			{
				Place(_navPulse, 186f - badgeW, 10f, badgeW, 20f);
			}

			bool hover = _navHovered && !active;
			Color idleIcon = _idleNavIconColor;
			Color idleLabel = _idleNavLabelColor;
			_nativeNavFade.color = active
				? new Color(_accent.r, _accent.g, _accent.b, 0.22f)
				: (hover ? new Color(_accent.r, _accent.g, _accent.b, 0.095f) : Color.clear);
			if ((bool)_nativeNavGlow)
			{
				_nativeNavGlow.color = active
					? new Color(_accent.r, _accent.g, _accent.b, 0.75f)
					: (hover ? new Color(_accent.r, _accent.g, _accent.b, 0.32f) : Color.clear);
			}
			if ((bool)_nativeNavIcon)
			{
				_nativeNavIcon.color = active ? _accent : (hover ? Color.Lerp(idleIcon, _accent, 0.55f) : idleIcon);
			}
			_navLabel.color = active ? Color.white : (hover ? Color.Lerp(idleLabel, Color.white, 0.7f) : idleLabel);
			_navLabel.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
		}

		string labelText = Plugin.L("Community", "Сообщество");
		if (_navLabel.text != labelText)
		{
			_navLabel.text = labelText;
		}
	}

	private void ToggleChannels()
	{
		if ((bool)_window && _window.activeSelf)
		{
			HideChannels();
		}
		else
		{
			OpenChannels();
		}
	}

	private void ReleaseNavigation()
	{
		RestoreCareerTitle();
		if ((bool)_window && _window.activeSelf)
		{
			SetNativeSelectionVisible(true);
		}
		if (_hideFromSidebar != null)
		{
			foreach (Button btn in _nativeNavButtons)
			{
				if ((bool)btn)
				{
					btn.onClick.RemoveListener(_hideFromSidebar);
				}
			}
			_hideFromSidebar = null;
		}
		_nativeNavButtons.Clear();
		_nativeNavFade = null;
		_nativeNavIcon = null;
		_nativeNavGlow = null;
		_navHovered = false;
		foreach (NavRow row in _shiftedNavRows)
		{
			if ((bool)row.Rect)
			{
				row.Rect.anchoredPosition = row.Position;
				row.Rect.localScale = row.Scale;
			}
		}
		_shiftedNavRows.Clear();
		Discard(_channelsNav);
		_channelsNav = null;
		_navPulse = null;
		_navNumber = null;
		_navLabel = null;
	}

	internal void SuspendChannels()
	{
		ReleaseNavigation();
		Discard(_window);
		_window = null;
		_surface = null;
		_channelsHost = null;
		_navSidebar = null;
		_sidebarGraceUntil = 0f;
	}

	internal void ResetChannels()
	{
		SuspendChannels();
		_channelPosts = Array.Empty<Article>();
		Array.Clear(_channelUnreadCounts, 0, _channelUnreadCounts.Length);
		_channelDay = int.MinValue;
		_channelRevision = int.MinValue;
		_selectedChannel = CommunityChannel.All;
		_channelTopicFilter = 0;
		_channelEntry = "";
		_channelSearch = "";
		_unreadOnly = false;
		_channelBatch = 1;
		_presentedMatches.Clear();
		_openedBox = null;
		_feedScrollRect = null;
		_readerScrollRect = null;
		_savedFeedScrollY = 0f;
		_savedReaderScrollY = 0f;
		_nextChannelsMount = 0f;
		_sidebarGraceUntil = 0f;
	}
}
