using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CS2Wire;

internal sealed partial class PressRoom
{
	private const int FeedBatchSize = 16;

	private static readonly CommunityChannel[] ChannelOrder = new CommunityChannel[5]
	{
		CommunityChannel.All,
		CommunityChannel.Retake,
		CommunityChannel.Cs2News,
		CommunityChannel.Cs3News,
		CommunityChannel.Chopper
	};

	private CommunityChannel _selectedChannel;

	private int _channelTopicFilter; // 0=All, 1=Transfers/Insiders, 2=Matches/Tournaments, 3=Opinions/Streams, 4=Rosters/Rankings

	private string _channelEntry = "";

	private string _channelSearch = "";

	private bool _unreadOnly;

	private int _channelBatch = 1;

	private int _shownChannelRevision = int.MinValue;

	private int _shownChannelDay = int.MinValue;

	private TMP_InputField _channelInput;

	private float _hubW;

	private float _hubH;

	private bool _wideHub;

	private readonly TMP_Text[] _railBadges = new TMP_Text[5];

	private int _channelDay = int.MinValue;

	private int _channelRevision = int.MinValue;

	private Article[] _channelPosts = Array.Empty<Article>();

	private readonly int[] _channelUnreadCounts = new int[5];

	private readonly int[] _channelTotalCounts = new int[5];

	private ScrollRect _feedScrollRect;

	private float _savedFeedScrollY;

	private ScrollRect _readerScrollRect;

	private float _savedReaderScrollY;

	private void OpenChannels()
	{
		if (!_channelsHost)
		{
			return;
		}
		CaptureChannelScrolls();
		Discard(_window);
		ReadTheme();
		_pageAtOpen = CurrentNativePage();
		_customPageAtOpen = Plugin.Core.CustomPageKey();
		_openedBox = null;

		_window = New("EM Community · Channels", _channelsHost);
		LayoutRebuilder.ForceRebuildLayoutImmediate(_channelsHost);
		RectTransform winRt = _window.GetComponent<RectTransform>();
		Stretch(winRt, 0f);
		float sideW = _navSidebar ? Math.Max(200f, _navSidebar.GetComponent<RectTransform>().rect.width) : 220f;
		float backdropTop = 76f;
		Transform headerTop = Plugin.Core.HeaderTop;
		if ((bool)headerTop)
		{
			RectTransform hRt = headerTop.GetComponent<RectTransform>();
			if ((bool)hRt && hRt.rect.height > 40f && hRt.rect.height < 140f)
			{
				Vector3 worldBottom = hRt.TransformPoint(new Vector3(0f, hRt.rect.yMin, 0f));
				Vector3 localBottom = _channelsHost.InverseTransformPoint(worldBottom);
				float computedBottom = _channelsHost.rect.yMax - localBottom.y;
				if (computedBottom > 50f && computedBottom < 130f)
				{
					backdropTop = computedBottom;
				}
				else
				{
					backdropTop = hRt.rect.height;
				}
			}
		}
		backdropTop = Math.Clamp(backdropTop, 68f, 98f);

		// Opaque backdrop covers 100% of the content area from EMSidebar to right edge & HeaderTop bottom to screen bottom
		// so underlying native/iamgri pages NEVER bleed through at top, bottom, or sides.
		winRt.offsetMin = new Vector2(sideW, 0f);
		winRt.offsetMax = new Vector2(0f, -backdropTop);
		_window.transform.SetAsLastSibling();
		Paint(_window, _pageBg, raycast: true, round: false);

		_lastHostW = _channelsHost.rect.width;
		_lastHostH = _channelsHost.rect.height;
		const float padX = 18f;
		const float padTop = 10f;
		const float padBottom = 14f;
		float availW = Math.Max(360f, _lastHostW - sideW - padX * 2f);
		float availH = Math.Max(280f, _lastHostH - backdropTop - padTop - padBottom);
		float scale = 1f;
		if (availW < 920f || availH < 480f)
		{
			scale = Math.Clamp(Math.Min(availW / 920f, availH / 480f), 0.45f, 1f);
		}
		_hubW = availW / scale;
		_hubH = availH / scale;
		_wideHub = _hubW >= 1000f;

		GameObject ws = New("Community workspace", _window.transform);
		RectTransform wsRt = ws.GetComponent<RectTransform>();
		wsRt.anchorMin = new Vector2(0f, 1f);
		wsRt.anchorMax = new Vector2(0f, 1f);
		wsRt.pivot = new Vector2(0f, 1f);
		wsRt.anchoredPosition = new Vector2(padX, -padTop);
		wsRt.sizeDelta = new Vector2(_hubW, _hubH);
		wsRt.localScale = Vector3.one * scale;
		_surface = ws.transform;

		ShowCommunityTitle();
		SetNativeSelectionVisible(false);
		RenderChannels();
	}

	private void CaptureChannelScrolls()
	{
		if ((bool)_feedScrollRect && (bool)_feedScrollRect.content)
		{
			_savedFeedScrollY = Math.Max(0f, _feedScrollRect.content.anchoredPosition.y);
		}
		if ((bool)_readerScrollRect && (bool)_readerScrollRect.content)
		{
			_savedReaderScrollY = Math.Max(0f, _readerScrollRect.content.anchoredPosition.y);
		}
	}

	private void HideChannels()
	{
		if ((bool)_window && _window.activeSelf)
		{
			CaptureChannelScrolls();
			_window.SetActive(false);
			SetNativeSelectionVisible(true);
			RestoreCareerTitle();
			_openedBox = null;
			RefreshNavBadge();
		}
	}

	internal void RefreshChannels()
	{
		RefreshChannelIndex();
		RefreshNavBadge();
		if ((bool)_window && _window.activeSelf)
		{
			if (_russian != Plugin.Russian)
			{
				OpenChannels();
			}
			else if (_openedBox == null && (_shownChannelRevision != _channelRevision || _shownChannelDay != _channelDay) && (!_channelInput || !_channelInput.isFocused))
			{
				RenderChannels();
			}
		}
	}

	private void RefreshChannelIndex()
	{
		if (_channelRevision == Plugin.Engine.Revision && _channelDay == Plugin.Engine.ChannelDay)
		{
			return;
		}
		_channelRevision = Plugin.Engine.Revision;
		_channelDay = Plugin.Engine.ChannelDay;
		_channelPosts = Plugin.Engine.ChannelPosts();
		Array.Clear(_channelUnreadCounts, 0, _channelUnreadCounts.Length);
		Array.Clear(_channelTotalCounts, 0, _channelTotalCounts.Length);
		foreach (Article a in _channelPosts)
		{
			CommunityChannel ch = WireEngine.ChannelOf(a);
			_channelTotalCounts[0]++;
			_channelTotalCounts[(int)ch]++;
			if (Plugin.Engine.ChannelUnread(a))
			{
				_channelUnreadCounts[0]++;
				_channelUnreadCounts[(int)ch]++;
			}
		}
		RefreshRailBadges();
	}

	private void RenderChannels(bool preserveFeedScroll = true, bool preserveReaderScroll = true)
	{
		if (!_surface || !_window || !_window.activeSelf)
		{
			return;
		}
		if (preserveFeedScroll)
		{
			if ((bool)_feedScrollRect && (bool)_feedScrollRect.content)
			{
				_savedFeedScrollY = Math.Max(0f, _feedScrollRect.content.anchoredPosition.y);
			}
		}
		else
		{
			_savedFeedScrollY = 0f;
		}
		if (preserveReaderScroll)
		{
			if ((bool)_readerScrollRect && (bool)_readerScrollRect.content)
			{
				_savedReaderScrollY = Math.Max(0f, _readerScrollRect.content.anchoredPosition.y);
			}
		}
		else
		{
			_savedReaderScrollY = 0f;
		}
		RefreshChannelIndex();
		RefreshNavBadge();
		ShowCommunityTitle();
		_shownChannelRevision = _channelRevision;
		_shownChannelDay = _channelDay;
		_russian = Plugin.Russian;

		_feedScrollRect = null;
		_readerScrollRect = null;
		Discard(_content);
		_content = New("Channel content", _surface);
		Stretch(_content.GetComponent<RectTransform>(), 0f);
		Transform root = _content.transform;
		_channelInput = null;
		Array.Clear(_railBadges, 0, _railBadges.Length);

		const float gap = 14f;
		float railW = _wideHub ? Math.Clamp(_hubW * 0.175f, 236f, 264f) : 216f;
		DrawChannelRail(root, railW, _hubH);

		Article[] filtered = FilteredPosts();
		Article selected = null;
		if (!string.IsNullOrEmpty(_channelEntry))
		{
			selected = _channelPosts.FirstOrDefault(p => p.Key == _channelEntry);
		}
		if (_wideHub && selected == null && filtered.Length > 0)
		{
			selected = filtered[0];
			_channelEntry = selected.Key;
		}

		float remX = railW + gap;
		float remW = _hubW - remX;

		if (_wideHub)
		{
			float feedW = Math.Clamp((remW - gap) * 0.44f, 370f, 540f);
			float readerX = remX + feedW + gap;
			float readerW = remW - feedW - gap;
			DrawFeedPane(root, remX, feedW, _hubH, filtered, selected?.Key ?? "");
			DrawReaderPane(root, readerX, readerW, _hubH, selected);
		}
		else
		{
			if (_openedBox != null || selected != null)
			{
				DrawReaderPane(root, remX, remW, _hubH, selected);
			}
			else
			{
				DrawFeedPane(root, remX, remW, _hubH, filtered, "");
			}
		}
	}

	private Article[] FilteredPosts()
	{
		return PostsFor(_selectedChannel)
			.Where(post => (!_unreadOnly || Plugin.Engine.ChannelUnread(post))
				&& MatchesTopicFilter(post, _channelTopicFilter)
				&& MatchesChannelSearch(post, _channelSearch))
			.ToArray();
	}

	private static bool MatchesTopicFilter(Article post, int filter)
	{
		if (filter == 0) return true;
		string key = post.Key ?? "";
		return filter switch
		{
			1 => post.Market != null || key.StartsWith("market", StringComparison.Ordinal) || key.StartsWith("club-deal:", StringComparison.Ordinal) || post.SenderKind == "insider",
			2 => post.BoxScore != null || key.StartsWith("match:", StringComparison.Ordinal) || key.StartsWith("swiss:", StringComparison.Ordinal) || key.StartsWith("winner:", StringComparison.Ordinal) || post.Evidence == "broadcast",
			3 => post.Evidence == "opinion" || post.SenderKind == "analyst" || post.SenderKind == "streamer" || post.SenderKind == "creator" || key.StartsWith("chopper-channel:", StringComparison.Ordinal),
			4 => key.StartsWith("lineup:", StringComparison.Ordinal) || key.StartsWith("rank:", StringComparison.Ordinal) || key.StartsWith("coach:", StringComparison.Ordinal) || key.StartsWith("retired:", StringComparison.Ordinal) || key.StartsWith("pause:", StringComparison.Ordinal) || key.StartsWith("awards:", StringComparison.Ordinal),
			_ => true
		};
	}

	// =========================================================================
	// PANE 1: LEFT CHANNEL RAIL
	// =========================================================================

	private void DrawChannelRail(Transform root, float width, float height)
	{
		Transform rail = CardSurface(root, "Channel rail", 0f, 0f, width, height, _panel, _line);

		// Eyebrow header
		TMP_Text eyebrow = Label(rail, Plugin.L("CHANNELS", "КАНАЛЫ"), 16f, 14f, width - 86f, 18f, 11f, _dim, bold: true);
		eyebrow.characterSpacing = 11f;

		int totalUnread = _channelUnreadCounts[0];
		if (totalUnread > 0)
		{
			string pillTxt = Plugin.L($"{totalUnread} new", $"{totalUnread} нов.");
			float pw = Math.Max(46f, 16f + pillTxt.Length * 6.5f);
			Transform pill = BadgePillSurface(rail, "Total unread", width - pw - 14f, 13f, pw, 20f, Color.Lerp(_well, _accent, 0.28f));
			Label(pill, pillTxt, 0f, 0f, pw, 20f, 10.5f, _accent, bold: true, center: true);
		}

		// 5 channel tiles
		float y = 42f;
		const float rowH = 58f;
		const float rowGap = 6f;
		for (int i = 0; i < ChannelOrder.Length; i++)
		{
			CommunityChannel ch = ChannelOrder[i];
			bool isSelected = _selectedChannel == ch;
			Color chColor = ChannelColor(ch);

			Color fill = isSelected
				? Color.Lerp(_card, chColor, 0.17f)
				: new Color(_card.r, _card.g, _card.b, 0.35f);
			Color border = isSelected
				? new Color(chColor.r, chColor.g, chColor.b, 0.45f)
				: new Color(_line.r, _line.g, _line.b, 0.08f);

			Transform row = InteractiveCard(rail, "Ch-" + ch, 10f, y, width - 20f, rowH, fill, border, () => SelectChannel(ch), pillRadius: true);
			if (isSelected)
			{
				Transform bar = BadgePillSurface(row, "Active bar", 3f, 11f, 3.5f, rowH - 22f, chColor);
				bar.SetAsLastSibling();
			}

			DrawCircleChannelAvatar(row, ch, 13f, 10f, 38f, isSelected ? chColor : Color.clear);

			float textX = 60f;
			float textW = width - 20f - textX - 42f;
			FitLabel(row, ChannelName(ch), textX, 10f, textW, 20f, 14f, isSelected ? Color.white : Ink, bold: true);
			FitLabel(row, ChannelHandle(ch), textX, 31f, textW + 8f, 16f, 11f, isSelected ? Color.Lerp(_muted, chColor, 0.35f) : _muted);

			// Unread badge capsule
			Transform badge = BadgePillSurface(row, "Unread badge", width - 20f - 36f, 19f, 26f, 20f, chColor);
			_railBadges[(int)ch] = Label(badge, "", 0f, 0f, 26f, 20f, 10.5f, BadgeInk(chColor), bold: true, center: true);

			y += rowH + rowGap;
		}
		RefreshRailBadges();

		// Divider
		y += 8f;
		Rule(rail, 14f, y, width - 28f);
		y += 14f;

		// Topic filters section
		TMP_Text filterEye = Label(rail, Plugin.L("TOPICS", "РУБРИКИ"), 16f, y, width - 32f, 16f, 10.5f, _dim, bold: true);
		filterEye.characterSpacing = 11f;
		y += 24f;

		string[] filterNames = new string[5]
		{
			Plugin.L("All", "Все"),
			Plugin.L("Transfers", "Инсайды"),
			Plugin.L("Matches", "Матчи"),
			Plugin.L("Takes", "Мнения"),
			Plugin.L("Rosters", "Составы")
		};
		float chipW = (width - 28f - 6f) * 0.5f;
		for (int i = 0; i < filterNames.Length; i++)
		{
			int idx = i;
			int col = i % 2;
			int rowIdx = i / 2;
			float cx = 14f + col * (chipW + 6f);
			float cy = y + rowIdx * 34f;
			float cw = (i == 4) ? (width - 28f) : chipW;
			bool active = _channelTopicFilter == idx;
			PillButton(rail, filterNames[i], cx, cy, cw, 28f, () =>
			{
				_channelTopicFilter = idx;
				_channelBatch = 1;
				_channelEntry = "";
				RenderChannels(preserveFeedScroll: false, preserveReaderScroll: false);
			}, active, _accent);
		}
		y += 3 * 34f + 8f;

		// Unread only toggle pill
		PillButton(rail,
			_unreadOnly ? Plugin.L("● Unread only", "● Только новые") : Plugin.L("○ Unread only", "○ Только новые"),
			14f, y, width - 28f, 30f, () =>
			{
				_unreadOnly = !_unreadOnly;
				_channelBatch = 1;
				_channelEntry = "";
				RenderChannels(preserveFeedScroll: false, preserveReaderScroll: false);
			}, _unreadOnly, _accent);

		// Bottom footer: Career archive summary + Mark all read
		float footerH = 74f;
		if (height - (y + 38f) >= footerH)
		{
			float fy = height - footerH - 12f;
			Rule(rail, 14f, fy - 8f, width - 28f);
			int chTotal = _channelTotalCounts[(int)_selectedChannel];
			int chUnread = _channelUnreadCounts[(int)_selectedChannel];
			FitLabel(rail,
				Plugin.L($"Archive: {chTotal} posts", $"В ленте: {chTotal} публ."),
				16f, fy, width - 32f, 18f, 11.5f, _muted);
			PillButton(rail,
				chUnread > 0 ? Plugin.L($"Mark read ({chUnread})", $"Прочитать ({chUnread})") : Plugin.L("All caught up", "Всё прочитано"),
				14f, fy + 26f, width - 28f, 32f, () =>
				{
					Plugin.Engine.ChannelRead(PostsFor(_selectedChannel));
					RenderChannels();
				}, chUnread > 0, ChannelColor(_selectedChannel));
		}
	}

	// =========================================================================
	// PANE 2: CENTER RICH CS2 MEDIA FEED
	// =========================================================================

	private void DrawFeedPane(Transform root, float x, float width, float height, Article[] posts, string selectedKey)
	{
		Color chColor = ChannelColor(_selectedChannel);
		Transform pane = CardSurface(root, "Feed pane", x, 0f, width, height, _panel, _line);

		// Channel header banner inside feed pane
		DrawCircleChannelAvatar(pane, _selectedChannel, 16f, 14f, 38f, chColor);
		FitLabel(pane, ChannelName(_selectedChannel), 64f, 12f, width - 120f, 22f, 17f, Ink, bold: true);
		FitLabel(pane, ChannelSummary(_selectedChannel), 64f, 34f, width - 120f, 16f, 11.5f, _muted);

		if (!_wideHub)
		{
			PillButton(pane, "×", width - 44f, 16f, 30f, 30f, HideChannels, false, _accent);
		}

		// Search row
		float searchY = 62f;
		bool hasSearch = _channelSearch.Length > 0;
		float clearW = hasSearch ? 32f : 0f;
		float findW = 68f;
		float inputW = width - 32f - findW - 8f - (hasSearch ? (clearW + 6f) : 0f);
		_channelInput = StyledInputField(pane, 16f, searchY, inputW, 32f, _channelSearch, Plugin.L("Search player, team, topic...", "Игрок, команда или тема..."));
		TMP_InputField capturedInput = _channelInput;
		capturedInput.onSubmit.AddListener((UnityAction<string>)(Action<string>)SearchChannels);

		PillButton(pane, Plugin.L("Find", "Найти"), 16f + inputW + 8f, searchY, findW, 32f, () => SearchChannels(capturedInput.text), false, chColor);
		if (hasSearch)
		{
			PillButton(pane, "×", 16f + inputW + 8f + findW + 6f, searchY, clearW, 32f, () => SearchChannels(""), false, _muted);
		}

		Rule(pane, 16f, 104f, width - 32f);

		float listY = 112f;
		float listH = height - listY - 12f;

		if (posts.Length == 0)
		{
			string emptyMsg = _channelSearch.Length > 0
				? Plugin.L("Nothing matches this search.", "По этому запросу публикаций не найдено.")
				: (_unreadOnly
					? Plugin.L("You’re all caught up in this channel.", "Все публикации в этом канале уже прочитаны.")
					: Plugin.L("Posts will appear here as matches, transfers, and storylines unfold in your career.", "Публикации появятся здесь по ходу карьеры — после матчей, трансферов и инсайдов."));
			Label(pane, emptyMsg, 28f, listY + 40f, width - 56f, 90f, 14f, _muted, bold: false, center: true, wrap: true);
			return;
		}

		int showCount = Math.Min(posts.Length, _channelBatch * FeedBatchSize);
		bool hasMore = showCount < posts.Length;

		// Pre-compute heights so every card fits its signature widget cleanly
		float[] cardHeights = new float[showCount];
		float totalContentH = 4f;
		for (int i = 0; i < showCount; i++)
		{
			cardHeights[i] = EstimateCardHeight(posts[i]);
			totalContentH += cardHeights[i] + 10f;
		}
		if (hasMore)
		{
			totalContentH += 44f;
		}

		float finalContentH = Math.Max(listH, totalContentH);
		Transform scroll = ChannelScroll(pane, 12f, listY, width - 24f, listH, finalContentH, _savedFeedScrollY, out _feedScrollRect);
		float cardW = width - 30f;
		float curY = 2f;

		for (int i = 0; i < showCount; i++)
		{
			Article post = posts[i];
			float chH = cardHeights[i];
			DrawPostCard(scroll, post, 2f, curY, cardW, chH, post.Key == selectedKey);
			curY += chH + 10f;
		}

		if (hasMore)
		{
			int remaining = posts.Length - showCount;
			PillButton(scroll,
				Plugin.L($"Load more ({remaining} older)", $"Показать ещё ({remaining})"),
				2f, curY + 2f, cardW, 34f, () =>
				{
					_channelBatch++;
					RenderChannels();
				}, false, chColor);
		}
	}

	private static float EstimateCardHeight(Article post)
	{
		if (post.BoxScore?.Winner != null && post.BoxScore.Loser != null)
		{
			return 136f;
		}
		if (post.Market != null)
		{
			return 134f;
		}
		if (!string.IsNullOrWhiteSpace(post.EditorialQuote))
		{
			return 138f;
		}
		return 118f;
	}

	private void DrawPostCard(Transform parent, Article post, float x, float y, float width, float height, bool isSelected)
	{
		CommunityChannel ch = WireEngine.ChannelOf(post);
		Color chColor = ChannelColor(ch);
		bool unread = Plugin.Engine.ChannelUnread(post);

		Color cardBg = isSelected
			? Color.Lerp(_card, chColor, 0.16f)
			: Color.Lerp(_card, chColor, unread ? 0.055f : 0.01f);
		Color cardBorder = isSelected
			? new Color(chColor.r, chColor.g, chColor.b, 0.62f)
			: (unread ? new Color(chColor.r, chColor.g, chColor.b, 0.26f) : _line);

		Transform card = InteractiveCard(parent, "Post-" + post.Key, x, y, width, height, cardBg, cardBorder, () => OpenChannelPost(post), pillRadius: false);

		// Left vertical unread / selected accent bar
		if (unread || isSelected)
		{
			BadgePillSurface(card, "Accent strip", 4f, 12f, 3f, height - 24f, chColor);
		}

		// Row 1: Channel avatar + channel/author + rubric pill + date
		DrawCircleChannelAvatar(card, ch, 14f, 10f, 24f, Color.clear);

		string chName = ChannelName(ch);
		string byline = WireEngine.BylineFor(post);
		string headerLeft = (!string.IsNullOrEmpty(byline) && !string.Equals(byline, chName, StringComparison.OrdinalIgnoreCase))
			? (chName + " · " + byline)
			: chName;

		string rubric = PostRubric(post, ch);
		Color rubricColor = PostRubricColor(post, chColor);
		float dateW = 58f;
		float rubricW = Math.Clamp(20f + rubric.Length * 7.4f, 58f, 136f);
		float leftMaxW = Math.Max(70f, width - 46f - dateW - rubricW - 22f);

		FitLabel(card, headerLeft, 45f, 11f, leftMaxW, 20f, 12f, chColor, bold: true);

		// Rubric pill
		float rubricX = width - dateW - rubricW - 14f;
		Transform rPill = BadgePillSurface(card, "Rubric", rubricX, 12f, rubricW, 19f, Color.Lerp(_well, rubricColor, 0.25f));
		TMP_Text rLbl = Label(rPill, rubric, 5f, 0f, rubricW - 10f, 19f, 9.5f, rubricColor, bold: true, center: true);
		rLbl.fontSizeMin = 8f;
		rLbl.fontSizeMax = 9.5f;
		rLbl.enableAutoSizing = true;

		// Date + unread dot
		FitLabel(card, DateShort(post.Day), width - dateW - 12f, 12f, dateW - (unread ? 10f : 0f), 19f, 10.5f, _dim, bold: false, center: true);
		if (unread)
		{
			BadgePillSurface(card, "Dot", width - 16f, 18f, 7f, 7f, chColor);
		}

		// Row 2: Consistent Bold Headline (no per-card autosize jumping)
		TMP_Text cardHead = Label(card, post.Title, 14f, 38f, width - 28f, 39f, 14.5f, isSelected ? Color.white : Ink, bold: true, center: false, wrap: true, top: true);
		cardHead.overflowMode = TextOverflowModes.Ellipsis;

		// Row 3: Signature Visual Widget by Post Type
		float bodyY = 82f;
		float bodyW = width - 28f;
		float bodyH = height - bodyY - 10f;

		if (post.BoxScore?.Winner != null && post.BoxScore.Loser != null)
		{
			// Mini CS2 Scoreboard strip
			Transform strip = PillSurface(card, "Score strip", 14f, bodyY, bodyW, bodyH, Color.Lerp(_well, chColor, 0.08f), new Color(chColor.r, chColor.g, chColor.b, 0.22f));
			float scoreW = 62f;
			float sideW = (bodyW - scoreW - 20f) * 0.5f;
			FitLabel(strip, post.BoxScore.Winner.Name, 10f, 4f, sideW, bodyH - 8f, 13.5f, Ink, bold: true);
			Transform scPill = BadgePillSurface(strip, "Score", 10f + sideW + 4f, (bodyH - 24f) * 0.5f, scoreW - 8f, 24f, Color.Lerp(_well, chColor, 0.34f));
			Label(scPill, post.BoxScore.Result ?? "", 0f, 0f, scoreW - 8f, 24f, 13f, chColor, bold: true, center: true);
			FitLabel(strip, post.BoxScore.Loser.Name, 10f + sideW + scoreW, 4f, sideW, bodyH - 8f, 13.5f, _muted, bold: false);
		}
		else if (post.Market != null)
		{
			// RETAKE NEWS signature transfer strip
			Transform strip = PillSurface(card, "Transfer strip", 14f, bodyY, bodyW, bodyH, Color.Lerp(_well, chColor, 0.09f), new Color(chColor.r, chColor.g, chColor.b, 0.24f));
			string statusTag = MarketStatusLabel(post.Market);
			float stW = Math.Clamp(24f + statusTag.Length * 7.8f, 78f, 148f);
			Transform stPill = BadgePillSurface(strip, "Status", 8f, (bodyH - 22f) * 0.5f, stW, 22f, Color.Lerp(_well, rubricColor, 0.32f));
			TMP_Text stLbl = Label(stPill, statusTag, 5f, 0f, stW - 10f, 22f, 10f, rubricColor, bold: true, center: true);
			stLbl.fontSizeMin = 8.2f;
			stLbl.fontSizeMax = 10f;
			stLbl.enableAutoSizing = true;

			string route = post.Card?.Subtitle;
			if (string.IsNullOrEmpty(route))
			{
				route = PostPreview(post);
			}
			string playerLead = !string.IsNullOrEmpty(post.Card?.Title) ? (post.Card.Title + "  ·  " + route) : route;
			FitLabel(strip, playerLead, stW + 16f, 4f, bodyW - stW - 24f, bodyH - 8f, 13f, Ink, bold: true);
		}
		else if (!string.IsNullOrWhiteSpace(post.EditorialQuote))
		{
			// Authentic Telegram Quote Callout strip
			Transform quoteBox = PillSurface(card, "Quote strip", 14f, bodyY, bodyW, bodyH, Color.Lerp(_well, chColor, 0.11f), new Color(chColor.r, chColor.g, chColor.b, 0.22f));
			BadgePillSurface(quoteBox, "Quote bar", 0f, 5f, 3f, bodyH - 10f, chColor);
			string speaker = AuthorProfiles.Virtual(post) ? AuthorProfiles.Name(post) : byline;
			float qX = 10f;
			if (!string.IsNullOrEmpty(speaker) && AuthorProfiles.Virtual(post))
			{
				DrawCircleAuthorAvatar(quoteBox, speaker, 9f, (bodyH - 24f) * 0.5f, 24f);
				qX = 40f;
			}
			else if (ch == CommunityChannel.Chopper)
			{
				DrawCircleChannelAvatar(quoteBox, CommunityChannel.Chopper, 9f, (bodyH - 24f) * 0.5f, 24f, Color.clear);
				qX = 40f;
			}
			TMP_Text qTxt = Label(quoteBox, "«" + post.EditorialQuote.Trim() + "»", qX, 4f, bodyW - qX - 10f, bodyH - 8f, 12f, Color.Lerp(Ink, _muted, 0.2f), bold: false, center: false, wrap: true, top: true);
			qTxt.overflowMode = TextOverflowModes.Ellipsis;
		}
		else
		{
			string preview = PostPreview(post);
			TMP_Text pTxt = Label(card, preview, 14f, bodyY, bodyW, bodyH, 12.5f, _muted, bold: false, center: false, wrap: true, top: true);
			pTxt.overflowMode = TextOverflowModes.Ellipsis;
		}
	}

	// =========================================================================
	// PANE 3: RIGHT LIVE EDITORIAL READER
	// =========================================================================

	private void DrawReaderPane(Transform root, float x, float width, float height, Article rawArticle)
	{
		Transform pane = CardSurface(root, "Reader pane", x, 0f, width, height, _panel, _line);

		if (_openedBox != null)
		{
			RenderChannelBoxScore(pane, _openedBox, width, height);
			return;
		}

		if (rawArticle == null)
		{
			PillButton(pane, "×", width - 44f, 14f, 30f, 30f, HideChannels, false, _accent);
			Label(pane,
				Plugin.L("Select any post from the feed to read the full story, quotes, and match breakdown.", "Выберите публикацию в ленте слева — здесь откроется полный разбор, цитаты и карточки игроков."),
				36f, height * 0.38f, width - 72f, 80f, 15f, _muted, bold: false, center: true, wrap: true);
			return;
		}

		Article article = DisplayArticle(rawArticle);
		CommunityChannel ch = WireEngine.ChannelOf(article);
		Color chColor = ChannelColor(ch);

		// Reader Top Bar
		float leftCursor = 16f;
		if (!_wideHub)
		{
			PillButton(pane, Plugin.L("‹ Feed", "‹ Лента"), leftCursor, 14f, 86f, 30f, () =>
			{
				_channelEntry = "";
				RenderChannels();
			}, false, chColor);
			leftCursor += 94f;
		}

		DrawCircleChannelAvatar(pane, ch, leftCursor, 12f, 34f, chColor);
		string byline = WireEngine.BylineFor(article);
		string chLabel = ChannelName(ch);
		string authorLine = (!string.IsNullOrEmpty(byline) && !string.Equals(byline, chLabel, StringComparison.OrdinalIgnoreCase))
			? (chLabel + "  ·  " + byline)
			: chLabel;

		// Right-side action buttons
		float rightCursor = width - 16f;
		PillButton(pane, "×", rightCursor - 30f, 14f, 30f, 30f, HideChannels, false, _accent);
		rightCursor -= 38f;

		if (article.BoxScore != null)
		{
			float statsW = 134f;
			PillButton(pane, Plugin.L("Match stats", "Таблица матча"), rightCursor - statsW, 14f, statsW, 30f, () =>
			{
				_openedBox = article;
				RenderChannels();
			}, true, chColor);
			rightCursor -= statsW + 8f;
		}

		CardFigure tournament = TournamentLink(article);
		if (tournament != null)
		{
			float tournW = 112f;
			PillButton(pane, Plugin.L("Tournament ↗", "Турнир ↗"), rightCursor - tournW, 14f, tournW, 30f, () => OpenFigure(tournament), false, chColor);
			rightCursor -= tournW + 8f;
		}

		float metaMaxW = Math.Max(100f, rightCursor - (leftCursor + 44f));
		FitLabel(pane, authorLine, leftCursor + 44f, 10f, metaMaxW, 20f, 15f, chColor, bold: true);
		FitLabel(pane, DateShort(article.Day) + "  ·  " + WireEngine.EvidenceLabel(WireEngine.EvidenceFor(article)), leftCursor + 44f, 31f, metaMaxW, 16f, 11.5f, _muted);

		Rule(pane, 16f, 56f, width - 32f);

		// Prepare body, quote, figures, mentions, and related thread
		CardFigure[] figures = article.Card?.Figures?.Where(f => f != null).ToArray() ?? Array.Empty<CardFigure>();
		float graphicH = (article.Card != null) ? 204f : 0f;

		string bodyText = (article.Body ?? "").Trim();
		string quoteText = (article.EditorialQuote ?? "").Trim();
		if (!string.IsNullOrEmpty(quoteText))
		{
			if (bodyText.EndsWith(quoteText, StringComparison.Ordinal))
			{
				bodyText = bodyText.Substring(0, bodyText.Length - quoteText.Length).TrimEnd();
			}
			else if (bodyText.Contains(quoteText, StringComparison.Ordinal) && bodyText.StartsWith(quoteText, StringComparison.Ordinal))
			{
				bodyText = bodyText.Substring(quoteText.Length).TrimStart();
			}
		}

		// Collect unique clickable mentions (players, coaches, teams, tournament) — never allow blank labels
		List<CardFigure> mentions = new List<CardFigure>();
		HashSet<string> seenMention = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (CardFigure fig in figures)
		{
			if (fig != null && !string.IsNullOrEmpty(fig.Id) && !string.IsNullOrWhiteSpace(fig.Label) && Plugin.Core.CanOpen(fig) && seenMention.Add(fig.Kind + ":" + fig.Id))
			{
				mentions.Add(fig);
			}
		}
		if (tournament != null && !string.IsNullOrWhiteSpace(tournament.Label) && seenMention.Add(tournament.Kind + ":" + tournament.Id))
		{
			mentions.Add(tournament);
		}

		Article[] related = _channelPosts
			.Where(a => a.Key != article.Key && WireEngine.TopicKey(a) == WireEngine.TopicKey(article))
			.Take(4)
			.ToArray();

		// Measure text heights accurately for the exact reader width (consistent fixed typography, zero clipping)
		float innerW = width - 44f;
		GameObject measureGo = New("Measure", pane);
		TMP_Text mTitle = Label(measureGo.transform, article.Title, 0f, 0f, innerW, 140f, 20.5f, Ink, bold: true, center: false, wrap: true, top: true);
		mTitle.ForceMeshUpdate();
		float titleH = Math.Clamp(mTitle.GetPreferredValues(article.Title ?? "", innerW, 0f).y + 12f, 32f, 110f);

		TMP_Text mBody = Label(measureGo.transform, bodyText, 0f, 0f, innerW, 300f, 15f, Ink, bold: false, center: false, wrap: true, top: true);
		mBody.ForceMeshUpdate();
		float bodyH = (bodyText.Length == 0) ? 0f : Math.Max(28f, mBody.GetPreferredValues(bodyText, innerW, 0f).y + 14f);

		float quoteH = 0f;
		if (!string.IsNullOrEmpty(quoteText))
		{
			float qTextW = innerW - 36f;
			TMP_Text mQuote = Label(measureGo.transform, "«" + quoteText + "»", 0f, 0f, qTextW, 240f, 15f, Ink, bold: false, center: false, wrap: true, top: true);
			mQuote.ForceMeshUpdate();
			quoteH = Math.Max(84f, 48f + mQuote.GetPreferredValues("«" + quoteText + "»", qTextW, 0f).y + 20f);
		}
		Discard(measureGo);

		int mentionRows = 0;
		if (mentions.Count > 0)
		{
			mentionRows = 1;
			float testX = 4f;
			foreach (CardFigure fig in mentions)
			{
				float cw = Math.Clamp(24f + ((fig.Label ?? "").Length + 2) * 7.2f, 78f, Math.Min(260f, innerW));
				if (testX > 4f && testX + cw > innerW + 4f)
				{
					mentionRows++;
					testX = 4f;
				}
				testX += cw + 8f;
			}
		}
		float mentionsH = (mentionRows > 0) ? (24f + mentionRows * 38f) : 0f;
		float relatedH = (related.Length > 0) ? (34f + related.Length * 44f) : 0f;
		float totalH = 14f + titleH + 12f
			+ (graphicH > 0f ? (graphicH + 16f) : 0f)
			+ (bodyH > 0f ? (bodyH + 14f) : 0f)
			+ (quoteH > 0f ? (quoteH + 16f) : 0f)
			+ (mentionsH > 0f ? (mentionsH + 12f) : 0f)
			+ relatedH + 24f;

		float scrollY = 64f;
		float scrollH = height - scrollY - 12f;
		Transform scroll = ChannelScroll(pane, 16f, scrollY, width - 32f, scrollH, Math.Max(scrollH, totalH), _savedReaderScrollY, out _readerScrollRect);

		float y = 8f;

		// 1. Headline (consistent 20.5f Bold wrapped cleanly inside innerW — never clips right edge!)
		TMP_Text headTxt = Label(scroll, article.Title, 4f, y, innerW, titleH, 20.5f, Color.white, bold: true, center: false, wrap: true, top: true);
		headTxt.overflowMode = TextOverflowModes.Ellipsis;
		y += titleH + 12f;

		// 2. Editorial Visual Cover Graphic
		if (graphicH > 0f)
		{
			Transform graphicCard = CardSurface(scroll, "Editorial graphic", 4f, y, innerW, graphicH, Color.Lerp(_well, chColor, 0.12f), new Color(chColor.r, chColor.g, chColor.b, 0.30f));
			AddGlow(graphicCard, chColor, innerW, graphicH);
			DrawChannelGraphic(graphicCard, ch, article, figures, innerW, graphicH, chColor);
			y += graphicH + 16f;
		}

		// 3. Body Copy
		if (bodyH > 0f)
		{
			TMP_Text bTxt = Label(scroll, bodyText, 4f, y, innerW, bodyH, 15f, Color.Lerp(Ink, _muted, 0.12f), bold: false, center: false, wrap: true, top: true);
			bTxt.overflowMode = TextOverflowModes.Overflow;
			y += bodyH + 14f;
		}

		// 4. Dedicated Telegram-style Speaker Quote Callout
		if (quoteH > 0f)
		{
			Transform qCard = PillSurface(scroll, "Speaker quote", 4f, y, innerW, quoteH, Color.Lerp(_well, chColor, 0.15f), new Color(chColor.r, chColor.g, chColor.b, 0.34f));
			BadgePillSurface(qCard, "Quote rule", 0f, 8f, 3.5f, quoteH - 16f, chColor);

			string speakerName = AuthorProfiles.Virtual(article) ? AuthorProfiles.Name(article) : (!string.IsNullOrEmpty(byline) ? byline : ChannelName(ch));
			string speakerRole = (ch == CommunityChannel.Chopper)
				? Plugin.L("chopper:O · personal channel", "chopper:O · личный канал")
				: AuthorRoleLabel(article);

			if (ch == CommunityChannel.Chopper)
			{
				DrawCircleChannelAvatar(qCard, CommunityChannel.Chopper, 14f, 10f, 30f, chColor);
			}
			else if (AuthorProfiles.Virtual(article))
			{
				DrawCircleAuthorAvatar(qCard, speakerName, 14f, 10f, 30f);
			}
			else
			{
				DrawCircleChannelAvatar(qCard, ch, 14f, 10f, 30f, Color.clear);
			}

			FitLabel(qCard, speakerName, 52f, 9f, innerW - 66f, 18f, 13.5f, chColor, bold: true);
			FitLabel(qCard, speakerRole, 52f, 26f, innerW - 66f, 14f, 10.5f, _muted);
			Label(qCard, "«" + quoteText + "»", 16f, 46f, innerW - 32f, quoteH - 54f, 15f, Ink, bold: false, center: false, wrap: true, top: true);
			y += quoteH + 16f;
		}

		// 5. Clickable Mention Chips (auto-wrapping rows, never blank)
		if (mentions.Count > 0)
		{
			TMP_Text mEye = Label(scroll, Plugin.L("MENTIONED IN POST", "УПОМИНАНИЯ В ПОСТЕ"), 4f, y, innerW, 16f, 10.5f, _dim, bold: true);
			mEye.characterSpacing = 11f;
			y += 22f;

			float chipX = 4f;
			foreach (CardFigure fig in mentions)
			{
				CardFigure captured = fig;
				string lbl = fig.Label.Trim() + " ↗";
				float cw = Math.Clamp(24f + lbl.Length * 7.2f, 78f, Math.Min(260f, innerW));
				if (chipX > 4f && chipX + cw > innerW + 4f)
				{
					chipX = 4f;
					y += 38f;
				}
				PillButton(scroll, lbl, chipX, y, cw, 30f, () => OpenFigure(captured), false, chColor);
				chipX += cw + 8f;
			}
			y += 42f;
		}

		// 6. Related Coverage Thread across all channels
		if (related.Length > 0)
		{
			Rule(scroll, 4f, y, innerW);
			y += 12f;
			TMP_Text rEye = Label(scroll, Plugin.L("ALSO ON THIS STORY", "ПО ЭТОЙ ТЕМЕ В ДРУГИХ КАНАЛАХ"), 4f, y, innerW, 18f, 10.5f, _dim, bold: true);
			rEye.characterSpacing = 11f;
			y += 24f;

			foreach (Article rel in related)
			{
				Article other = rel;
				CommunityChannel oCh = WireEngine.ChannelOf(other);
				Color oCol = ChannelColor(oCh);
				Transform rRow = InteractiveCard(scroll, "Rel-" + other.Key, 4f, y, innerW, 38f, Color.Lerp(_card, oCol, 0.06f), _line, () => OpenChannelPost(other), pillRadius: true);
				DrawCircleChannelAvatar(rRow, oCh, 8f, 7f, 24f, Color.clear);
				FitLabel(rRow, ChannelName(oCh), 40f, 9f, 108f, 20f, 11.5f, oCol, bold: true);
				FitLabel(rRow, other.Title, 152f, 9f, innerW - 182f, 20f, 12.5f, Ink);
				FitLabel(rRow, "›", innerW - 24f, 8f, 16f, 22f, 16f, _muted, bold: false, center: true);
				y += 44f;
			}
		}
	}

	private void RenderChannelBoxScore(Transform root, Article article, float width, float height)
	{
		SeriesBoxScore box = article?.BoxScore;
		if (box == null || box.Winner == null || box.Loser == null)
		{
			_openedBox = null;
			RenderChannels();
			return;
		}
		Color chColor = ChannelColor(WireEngine.ChannelOf(article));

		PillButton(root, Plugin.L("‹ Back to post", "‹ К посту"), 16f, 14f, 116f, 30f, () =>
		{
			_openedBox = null;
			RenderChannels();
		}, false, chColor);
		FitLabel(root, Plugin.L("Match statistics", "Таблица матча"), 144f, 12f, width - 290f, 34f, 20f, Ink, bold: true);

		CardFigure tournament = TournamentLink(article);
		if (tournament != null)
		{
			PillButton(root, Plugin.L("Tournament ↗", "Турнир ↗"), width - 166f, 14f, 112f, 30f, () => OpenFigure(tournament), false, chColor);
		}
		PillButton(root, "×", width - 46f, 14f, 30f, 30f, HideChannels, false, _accent);

		Rule(root, 16f, 54f, width - 32f);

		// Score banner
		Transform banner = PillSurface(root, "Score banner", 16f, 66f, width - 32f, 44f, Color.Lerp(_well, chColor, 0.14f), new Color(chColor.r, chColor.g, chColor.b, 0.30f));
		FitLabel(banner, $"{box.Winner.Name}   {box.Result}   {box.Loser.Name}", 16f, 4f, width - 64f, 36f, 20f, Color.white, bold: true, center: true);

		// Two responsive team tables side-by-side (or stacked if narrow)
		float colGap = 12f;
		float tableY = 122f;
		float tableH = Math.Min(334f, height - tableY - 40f);
		if (width >= 620f)
		{
			float colW = (width - 32f - colGap) * 0.5f;
			DrawResponsiveScoreTable(root, box.Winner, 16f, tableY, colW, tableH, chColor, winner: true);
			DrawResponsiveScoreTable(root, box.Loser, 16f + colW + colGap, tableY, colW, tableH, _muted, winner: false);
		}
		else
		{
			Transform scroll = ChannelScroll(root, 16f, tableY, width - 32f, height - tableY - 36f, 680f);
			DrawResponsiveScoreTable(scroll, box.Winner, 0f, 0f, width - 38f, 326f, chColor, winner: true);
			DrawResponsiveScoreTable(scroll, box.Loser, 0f, 338f, width - 38f, 326f, _muted, winner: false);
		}

		FitLabel(root,
			Plugin.L("K–D: kills & deaths   ·   +/–: differential   ·   ADR: avg damage per round", "K–D — фраги и смерти   ·   +/– — разница   ·   ADR — урон за раунд"),
			18f, height - 28f, width - 36f, 20f, 11.5f, _dim, bold: false, center: true);
	}

	private void DrawResponsiveScoreTable(Transform parent, ScoreTeam team, float x, float y, float w, float h, Color tint, bool winner)
	{
		Transform card = CardSurface(parent, "ScoreTable-" + team.Id, x, y, w, h, _card, _line);
		Transform head = PillSurface(card, "Team head", 8f, 8f, w - 16f, 34f, Color.Lerp(_well, tint, winner ? 0.22f : 0.08f), new Color(tint.r, tint.g, tint.b, 0.25f));
		LinkFigure(head, new CardFigure(team.Name, "", team.Id, "team"), w - 16f, 34f);
		FitLabel(head, team.Name, 12f, 2f, w - 48f, 30f, 15.5f, Ink, bold: true);

		float adrW = 54f;
		float diffW = 46f;
		float kdW = 66f;
		float nameW = Math.Max(70f, w - 24f - kdW - diffW - adrW);
		Label(card, Plugin.L("Player", "Игрок"), 14f, 48f, nameW, 18f, 11f, _dim, bold: true);
		Label(card, "K–D", 14f + nameW, 48f, kdW, 18f, 11f, _dim, bold: true, center: true);
		Label(card, "+/–", 14f + nameW + kdW, 48f, diffW, 18f, 11f, _dim, bold: true, center: true);
		Label(card, "ADR", 14f + nameW + kdW + diffW, 48f, adrW, 18f, 11f, _dim, bold: true, center: true);

		ScorePlayer[] players = team.Players ?? Array.Empty<ScorePlayer>();
		if (players.Length == 0)
		{
			Label(card, Plugin.L("Stats unavailable.", "Статистика недоступна."), 14f, 78f, w - 28f, 26f, 13f, _muted);
			return;
		}
		int count = Math.Min(7, players.Length);
		float rowH = Math.Clamp((h - 76f) / Math.Max(5, count) - 4f, 26f, 42f);
		for (int i = 0; i < count; i++)
		{
			ScorePlayer p = players[i];
			if (p == null) continue;
			float ry = 70f + i * (rowH + 4f);
			Transform row = PillSurface(card, "Row-" + p.Id, 8f, ry, w - 16f, rowH, (i % 2 == 0) ? _well : Color.Lerp(_well, _card, 0.5f), new Color(_line.r, _line.g, _line.b, 0.14f));
			LinkFigure(row, new CardFigure(p.Name, "", p.Id), w - 16f, rowH);
			FitLabel(row, p.Name, 10f, 0f, nameW - 6f, rowH, 13.5f, Ink, bold: true);
			Label(row, $"{p.Kills}–{p.Deaths}", 6f + nameW, 0f, kdW, rowH, 13f, Ink, bold: false, center: true);
			int diff = p.Kills - p.Deaths;
			Color diffCol = (diff > 0) ? new Color32(100, 220, 155, 255) : ((diff < 0) ? new Color32(235, 115, 120, 255) : _muted);
			Label(row, $"{diff:+0;-0;0}", 6f + nameW + kdW, 0f, diffW, rowH, 12.5f, diffCol, bold: true, center: true);
			Label(row, $"{p.Adr:F1}", 6f + nameW + kdW + diffW, 0f, adrW - 8f, rowH, 12.5f, Ink, bold: false, center: true);
		}
	}

	// =========================================================================
	// EDITORIAL COVER GRAPHICS (WITH ALL BUGS FIXED)
	// =========================================================================

	private void DrawChannelGraphic(Transform root, CommunityChannel channel, Article article, CardFigure[] figures, float width, float height, Color accent)
	{
		StoryCard card = article.Card;
		bool isSwiss = ((article.Key != null && article.Key.StartsWith("swiss:", StringComparison.Ordinal))
			|| (article.Thread != null && article.Thread.StartsWith("swiss:", StringComparison.Ordinal)))
			&& figures.Length == 3 && figures[0]?.Kind == "team" && figures[2]?.Kind == "team";

		if (article.Evidence == "broadcast" && figures.Length == 2)
		{
			BroadcastPoster(root, card, figures, width, height, accent);
			return;
		}
		if (isSwiss)
		{
			SwissPoster(root, article, card, figures, width, height, accent);
			return;
		}
		if ((channel == CommunityChannel.Retake || channel == CommunityChannel.Chopper) && article.Evidence == "opinion")
		{
			ChannelOpinionGraphic(root, channel, article, figures, width, height, accent);
			return;
		}
		if (!RenderEditorialCover(root, article, card, figures, width, height, accent, swiss: false))
		{
			if (figures.Length >= 3 && figures.All(f => f != null && f.Kind == "team"))
			{
				Standings(root, card, figures, width, height, accent);
			}
			else
			{
				LineupPoster(root, card, figures, width, height, accent);
			}
		}
	}

	private void ChannelOpinionGraphic(Transform root, CommunityChannel channel, Article article, CardFigure[] figures, float width, float height, Color accent)
	{
		float rightW = Math.Min(width * 0.36f, (channel == CommunityChannel.Chopper) ? 186f : 216f);
		bool twoAwp = article.CommunityAngle == "open-two-awp" || article.CommunityAngle == "market-crowded";
		CardFigure[] subjects = figures
			.Where(f => f != null && !string.IsNullOrEmpty(f.Id) && (f.Kind == "player" || f.Kind == "coach"))
			.Take(twoAwp ? 2 : 1)
			.ToArray();

		if (subjects.Length > 0)
		{
			float slotW = rightW / subjects.Length;
			for (int i = 0; i < subjects.Length; i++)
			{
				CoverPortrait(root, subjects[i], width - rightW - 10f + i * slotW, 10f, slotW - 6f, height - 20f, accent);
			}
		}
		else
		{
			float avSize = Math.Min(98f, height - 48f);
			DrawCircleChannelAvatar(root, channel, width - rightW * 0.5f - avSize * 0.5f - 8f, (height - avSize) * 0.5f, avSize, accent);
		}

		float leftW = width - rightW - 34f;
		// Top rubric + channel badge
		string badgeTxt = article.Card?.Label;
		if (string.IsNullOrEmpty(badgeTxt))
		{
			badgeTxt = ChannelName(channel);
		}
		float bw = Math.Clamp(18f + badgeTxt.Length * 6.5f, 70f, leftW);
		Transform bPill = BadgePillSurface(root, "Cover rubric", 14f, 12f, bw, 22f, Color.Lerp(_well, accent, 0.30f));
		Label(bPill, badgeTxt, 6f, 0f, bw - 12f, 22f, 10.5f, accent, bold: true, center: true);

		WrapFitLabel(root, article.Title, 14f, 42f, leftW, height - 92f, 24f, 14.5f, Color.white, bold: true);

		// Bottom speaker bar with circular avatar
		string speaker = AuthorProfiles.Virtual(article) ? AuthorProfiles.Name(article) : WireEngine.BylineFor(article);
		if (channel == CommunityChannel.Chopper)
		{
			DrawCircleChannelAvatar(root, CommunityChannel.Chopper, 14f, height - 38f, 26f, accent);
			FitLabel(root, ChannelName(CommunityChannel.Chopper) + "  ·  " + ChannelHandle(CommunityChannel.Chopper), 48f, height - 35f, leftW - 36f, 20f, 12.5f, _muted, bold: true);
		}
		else if (!string.IsNullOrEmpty(speaker))
		{
			if (AuthorProfiles.Virtual(article))
			{
				DrawCircleAuthorAvatar(root, speaker, 14f, height - 38f, 26f);
				FitLabel(root, speaker + "  ·  " + AuthorRoleLabel(article), 48f, height - 35f, leftW - 36f, 20f, 12.5f, _muted, bold: true);
			}
			else
			{
				FitLabel(root, speaker + "  ·  " + Plugin.L("Career commentary", "Комментарий в карьере"), 14f, height - 35f, leftW, 20f, 12.5f, _muted);
			}
		}
	}

	private bool RenderEditorialCover(Transform root, Article article, StoryCard card, CardFigure[] figures, float width, float height, Color accent, bool swiss)
	{
		if (width < 340f || swiss || article.Evidence == "broadcast")
		{
			return false;
		}
		bool isOpinion = article.Evidence == "opinion";
		bool isMarket = article.Market != null && !isOpinion;
		bool isMatch = article.BoxScore?.Winner != null && article.BoxScore.Loser != null && !isOpinion;
		if (!isOpinion && !isMarket && !isMatch)
		{
			return false;
		}

		bool twoAwpAngle = article.CommunityAngle == "open-two-awp" || article.CommunityAngle == "market-crowded";
		CardFigure[] validPlayers = figures.Where(f => f != null && f.Kind == "player" && !string.IsNullOrEmpty(f.Id)).Take(3).ToArray();
		bool multiAwp = twoAwpAngle && validPlayers.Length >= 2;

		CardFigure hero = figures.FirstOrDefault(f => f != null && !string.IsNullOrEmpty(f.Id) && (f.Kind == "player" || f.Kind == "coach"))
			?? figures.FirstOrDefault(f => f != null && f.Kind == "team" && !string.IsNullOrEmpty(f.Id));
		bool hasHero = hero != null && width >= 440f;
		float heroW = hasHero ? Math.Min(width * (multiAwp ? 0.41f : 0.33f), height * (multiAwp ? 1.68f : 1.32f)) : 0f;
		float leftW = width - 28f - (hasHero ? (heroW + 12f) : 0f);

		// Left accent rule
		BadgePillSurface(root, "Story accent", 0f, 10f, 3.5f, height - 20f, accent);
		FitLabel(root, card.Label, 14f, 10f, leftW, 18f, 12.5f, accent, bold: true);

		if (hasHero)
		{
			float heroX = width - 12f - heroW;
			if (multiAwp)
			{
				float slotW = (heroW + 6f) / validPlayers.Length;
				for (int i = 0; i < validPlayers.Length; i++)
				{
					CoverPortrait(root, validPlayers[i], heroX + i * slotW, 10f, slotW - 6f, height - 20f, accent);
				}
			}
			else
			{
				CoverPortrait(root, hero, heroX, 10f, heroW, height - 20f, accent);
			}
		}

		if (isMatch)
		{
			SeriesBoxScore box = article.BoxScore;
			float y = 36f;
			float logo = Math.Min(36f, leftW * 0.11f);
			float scoreW = Math.Clamp(leftW * 0.22f, 54f, 112f);
			float teamW = (leftW - scoreW) * 0.5f;

			void TeamBlock(ScoreTeam team, float bx, string role)
			{
				CardFigure fig = new CardFigure(team.Name, role, team.Id, "team");
				Transform tile = PillSurface(root, "Series team", bx, y, teamW, 48f, Color.Lerp(_well, accent, 0.12f), new Color(accent.r, accent.g, accent.b, 0.24f));
				LinkFigure(tile, fig, teamW, 48f);
				if (teamW > 102f)
				{
					Portrait(tile, fig, 6f, 7f, logo, 34f);
				}
				float tx = (teamW > 102f) ? (logo + 12f) : 8f;
				FitLabel(tile, team.Name, tx, 5f, Math.Max(20f, teamW - tx - 18f), 22f, 16f, Ink, bold: true);
				FitLabel(tile, role, tx, 27f, Math.Max(20f, teamW - tx - 8f), 15f, 10.5f, _muted);
			}

			TeamBlock(box.Winner, 14f, Plugin.L("Winner", "Победитель"));
			TeamBlock(box.Loser, 14f + teamW + scoreW, Plugin.L("Opponent", "Соперник"));
			FitLabel(root, box.Result, 14f + teamW, y + 2f, scoreW, 44f, 34f, accent, bold: true, center: true);

			CardFigure[] stats = figures.Where(f => f != null && string.IsNullOrEmpty(f.Id) && (f.Detail == "K–D" || f.Detail == "ADR")).Take(3).ToArray();
			if (stats.Length > 0)
			{
				CoverFacts(root, stats, 14f, height - 50f, leftW, 38f, accent);
			}
			else
			{
				string[] maps = article.MatchEditorial?.Maps;
				if (maps != null && maps.Length > 0 && height >= 148f)
				{
					FitLabel(root, string.Join("  ·  ", maps), 14f, height - 44f, leftW, 28f, 14f, _muted);
				}
			}
			return true;
		}

		string headline = isMarket ? card.Title : article.Title;
		float titleH = Math.Clamp(height * 0.24f, 32f, 58f);
		WrapFitLabel(root, headline, 14f, 32f, leftW, titleH, isMarket ? 34f : 26f, 14f, Color.white, bold: true);
		float subY = 34f + titleH;
		string byline = WireEngine.BylineFor(article);

		if (isMarket)
		{
			if (!string.IsNullOrEmpty(byline))
			{
				FitLabel(root, byline, 14f, subY, leftW, 18f, 13.5f, _muted);
			}
			CardFigure[] clubs = figures.Where(f => f?.Kind == "team").Take(3).ToArray();
			if (clubs.Length > 0)
			{
				float fy = Math.Max(subY + 22f, height - 50f);
				CoverFacts(root, clubs, 14f, fy, leftW, Math.Min(38f, height - fy - 10f), accent);
			}
			return true;
		}

		string subLine = string.IsNullOrEmpty(byline)
			? Plugin.L("In-game commentary", "Комментарий в карьере")
			: (byline + "  ·  " + Plugin.L("In-game commentary", "Комментарий в карьере"));
		FitLabel(root, subLine, 14f, subY, leftW, 19f, 13.5f, _muted);

		string quote = article.EditorialQuote;
		if (!string.IsNullOrWhiteSpace(quote) && height - subY >= 68f)
		{
			float qy = subY + 24f;
			float qh = height - qy - 12f;
			Transform qBox = PillSurface(root, "Comment excerpt", 14f, qy, leftW, qh, Color.Lerp(_well, accent, 0.16f), new Color(accent.r, accent.g, accent.b, 0.28f));
			BadgePillSurface(qBox, "Comment rule", 0f, 5f, 3f, qh - 10f, accent);
			WrapFitLabel(qBox, quote, 12f, 4f, leftW - 22f, qh - 8f, 16f, 11.5f, Ink);
		}
		else if (height >= 142f)
		{
			CardFigure[] ctx = figures.Where(f => f != null && f != hero && (f.Kind == "player" || f.Kind == "team" || f.Kind == "coach")).Take(3).ToArray();
			if (ctx.Length > 0)
			{
				CoverFacts(root, ctx, 14f, height - 46f, leftW, 35f, accent);
			}
		}
		return true;
	}

	private void CoverPortrait(Transform root, CardFigure figure, float x, float y, float width, float height, Color accent)
	{
		Transform tile = PillSurface(root, "Editorial portrait", x, y, width, height, Color.Lerp(_well, accent, 0.14f), new Color(accent.r, accent.g, accent.b, 0.28f));
		LinkFigure(tile, figure, width, height);
		Portrait(tile, figure, 5f, 3f, width - 10f, Math.Max(20f, height - 38f));
		Transform cap = PillSurface(tile, "Portrait caption", 2f, height - 34f, width - 4f, 32f, Color.Lerp(_panel, accent, 0.20f), Color.clear);
		FitLabel(cap, figure.Label, 4f, 1f, width - 12f, 17f, 14.5f, Ink, bold: true, center: true);
		FitLabel(cap, figure.Detail, 4f, 17f, width - 12f, 13f, 10.5f, _muted, bold: false, center: true);
	}

	private void CoverFacts(Transform root, CardFigure[] figures, float x, float y, float width, float height, Color accent)
	{
		if (figures.Length == 0 || height < 20f)
		{
			return;
		}
		float slot = (width + 6f) / figures.Length;
		for (int i = 0; i < figures.Length; i++)
		{
			CardFigure fig = figures[i];
			float tw = Math.Max(28f, slot - 6f);
			Transform tile = PillSurface(root, "Story detail", x + i * slot, y, tw, height, Color.Lerp(_panel, accent, 0.14f), new Color(accent.r, accent.g, accent.b, 0.24f));
			LinkFigure(tile, fig, tw, height);
			float w = Math.Max(16f, tw - (string.IsNullOrEmpty(fig.Id) ? 12f : 24f));
			FitLabel(tile, fig.Label, 6f, 2f, w, height * 0.54f, 15f, Ink, bold: true);
			FitLabel(tile, fig.Detail, 6f, height * 0.54f, Math.Max(16f, tw - 12f), height * 0.42f, 10.5f, _muted);
		}
	}

	// =========================================================================
	// PIXEL-BAKED ANTIALIASED CIRCULAR AVATARS (ZERO MASK / ZERO SQUARES!)
	// =========================================================================

	private void DrawCircleChannelAvatar(Transform root, CommunityChannel id, float x, float y, float size, Color ringColor)
	{
		if (ringColor.a > 0.01f)
		{
			GameObject ring = New("Avatar ring", root);
			Place(ring, x - 2f, y - 2f, size + 4f, size + 4f);
			Image rImg = ring.AddComponent<Image>();
			rImg.sprite = _circleSprite;
			rImg.color = new Color(ringColor.r, ringColor.g, ringColor.b, 0.78f);
			rImg.raycastTarget = false;
		}

		GameObject go = New("Channel avatar", root);
		Place(go, x, y, size, size);

		string slug = id switch
		{
			CommunityChannel.Retake => "retake",
			CommunityChannel.Cs2News => "cs2",
			CommunityChannel.Cs3News => "cs3",
			CommunityChannel.Chopper => "chopper",
			_ => ""
		};

		if (slug.Length > 0)
		{
			Texture2D circleTex = GetCircularChannelTexture(slug);
			if ((bool)circleTex)
			{
				RawImage raw = go.AddComponent<RawImage>();
				raw.texture = circleTex;
				raw.raycastTarget = false;
				return;
			}
		}

		// All channels or fallback: smooth circle disc + crisp icon
		Image disc = go.AddComponent<Image>();
		disc.sprite = _circleSprite;
		disc.color = Color.Lerp(_well, ChannelColor(id), 0.36f);
		disc.raycastTarget = false;

		if (id == CommunityChannel.All)
		{
			GameObject icon = New("Feed glyph", go.transform);
			Place(icon, size * 0.22f, size * 0.22f, size * 0.56f, size * 0.56f);
			RawImage gRaw = icon.AddComponent<RawImage>();
			gRaw.texture = CommunityGlyph();
			gRaw.color = Color.white;
			gRaw.raycastTarget = false;
		}
		else
		{
			Label(go.transform, slug.ToUpperInvariant(), 0f, 0f, size, size, size * 0.28f, Color.white, bold: true, center: true);
		}
	}

	private void DrawCircleAuthorAvatar(Transform root, string authorName, float x, float y, float size)
	{
		GameObject go = New("Author circle", root);
		Place(go, x, y, size, size);
		Texture2D circleTex = GetCircularAuthorTexture(authorName);
		if ((bool)circleTex)
		{
			RawImage raw = go.AddComponent<RawImage>();
			raw.texture = circleTex;
			raw.raycastTarget = false;
			return;
		}
		Color col = AuthorProfiles.ColorFor(authorName);
		Image disc = go.AddComponent<Image>();
		disc.sprite = _circleSprite;
		disc.color = col;
		disc.raycastTarget = false;
		Label(go.transform, AuthorProfiles.Mark(authorName), 0f, 0f, size, size, Math.Min(14f, size * 0.42f), Color.white, bold: true, center: true);
	}

	private Texture2D GetCircularChannelTexture(string slug)
	{
		string key = "community:circle:" + slug;
		if (_authorPortraits.TryGetValue(key, out Texture2D cached))
		{
			return cached;
		}
		Texture2D baked = null;
		try
		{
			using Stream s = typeof(PressRoom).Assembly.GetManifestResourceStream("community." + slug + "-avatar.jpg");
			if (s != null)
			{
				Texture2D src = Decode(ReadResource(s), readable: true);
				if ((bool)src)
				{
					baked = BakeCircularTexture(src, 128, topBias: false);
					UnityEngine.Object.Destroy(src);
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogDebug($"EM Community avatar {slug}: {ex.Message}");
		}
		_authorPortraits[key] = baked;
		return baked;
	}

	private Texture2D GetCircularAuthorTexture(string name)
	{
		name = AuthorProfiles.Canonical(name);
		string key = "author:circle:" + name;
		if (_authorPortraits.TryGetValue(key, out Texture2D cached))
		{
			return cached;
		}
		Texture2D baked = null;
		try
		{
			string portraitFile = AuthorProfiles.PortraitFile(name);
			if (portraitFile.Length != 0)
			{
				string swapRoot = Path.Combine(BepInEx.Paths.BepInExRootPath, "emskin", "swap");
				string bodyPath = Path.Combine(swapRoot, "bodies", portraitFile);
				string headPath = Path.Combine(swapRoot, "heads", portraitFile);
				string chosenPath = File.Exists(bodyPath) ? bodyPath : (File.Exists(headPath) ? headPath : null);
				if (chosenPath != null)
				{
					Texture2D src = Decode(File.ReadAllBytes(chosenPath), readable: true);
					Texture2D maskTex = null;
					try
					{
						if ((bool)src)
						{
							string alphaPath = Path.ChangeExtension(chosenPath, ".a.png");
							if (File.Exists(alphaPath))
							{
								maskTex = Decode(File.ReadAllBytes(alphaPath), readable: true);
								if ((bool)maskTex && maskTex.width == src.width && maskTex.height == src.height)
								{
									Color bg = Color.Lerp(_well, AuthorProfiles.ColorFor(name), 0.28f);
									Color32[] px = src.GetPixels32();
									Color32[] mk = maskTex.GetPixels32();
									for (int i = 0; i < px.Length; i++)
									{
										float a = mk[i].r / 255f;
										px[i] = new Color32(
											(byte)Mathf.RoundToInt(Mathf.Lerp(bg.r * 255f, px[i].r, a)),
											(byte)Mathf.RoundToInt(Mathf.Lerp(bg.g * 255f, px[i].g, a)),
											(byte)Mathf.RoundToInt(Mathf.Lerp(bg.b * 255f, px[i].b, a)),
											255);
									}
									src.SetPixels32(px);
									src.Apply(updateMipmaps: false, makeNoLongerReadable: false);
								}
							}
							baked = BakeCircularTexture(src, 96, topBias: true);
						}
					}
					finally
					{
						if ((bool)maskTex) UnityEngine.Object.Destroy(maskTex);
						if ((bool)src) UnityEngine.Object.Destroy(src);
					}
				}
			}
			if (!baked)
			{
				using Stream s = typeof(AuthorProfiles).Assembly.GetManifestResourceStream("emwire.author." + AuthorProfiles.Slug(name) + ".png");
				if (s != null && s.Length > 0 && s.Length <= 1048576)
				{
					Texture2D src = Decode(ReadResource(s), readable: true);
					if ((bool)src)
					{
						baked = BakeCircularTexture(src, 96, topBias: true);
						UnityEngine.Object.Destroy(src);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogDebug($"EM Community author circle {name}: {ex.Message}");
		}
		_authorPortraits[key] = baked;
		return baked;
	}

	private static Texture2D BakeCircularTexture(Texture2D src, int dstSize, bool topBias)
	{
		int sw = src.width;
		int sh = src.height;
		if (sw <= 1 || sh <= 1)
		{
			return null;
		}
		int crop = Math.Min(sw, sh);
		float x0 = (sw - crop) * 0.5f;
		// In Unity Texture2D y=0 is bottom, y=sh-1 is top
		float y0 = topBias ? (sh - crop) : ((sh - crop) * 0.5f);

		Color32[] dst = new Color32[dstSize * dstSize];
		float half = dstSize * 0.5f;
		float radius = half - 1.2f;
		for (int py = 0; py < dstSize; py++)
		{
			float dy = (py + 0.5f) - half;
			float v = (y0 + ((py + 0.5f) / dstSize) * crop) / sh;
			for (int px = 0; px < dstSize; px++)
			{
				float dx = (px + 0.5f) - half;
				float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;
				float edgeAlpha = Mathf.Clamp01(0.6f - dist);
				if (edgeAlpha <= 0.004f)
				{
					dst[py * dstSize + px] = new Color32(0, 0, 0, 0);
					continue;
				}
				float u = (x0 + ((px + 0.5f) / dstSize) * crop) / sw;
				Color c = src.GetPixelBilinear(u, v);
				dst[py * dstSize + px] = new Color32(
					(byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
					(byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
					(byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
					(byte)Mathf.RoundToInt(Mathf.Clamp01(c.a * edgeAlpha) * 255f));
			}
		}
		Texture2D tex = new Texture2D(dstSize, dstSize, TextureFormat.RGBA32, mipChain: false);
		tex.wrapMode = TextureWrapMode.Clamp;
		tex.filterMode = FilterMode.Bilinear;
		tex.SetPixels32(dst);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}

	// =========================================================================
	// IAMGRI-STYLE SDF UI HELPERS
	// =========================================================================

	private Transform CardSurface(Transform parent, string name, float x, float y, float w, float h, Color fill, Color border)
	{
		GameObject go = New(name, parent);
		Place(go, x, y, w, h);
		Image img = go.AddComponent<Image>();
		img.sprite = _cardFill;
		img.type = Image.Type.Sliced;
		img.color = fill;
		img.raycastTarget = false;
		if (border.a > 0.01f)
		{
			AddBorder(go.transform, _cardRing, border);
		}
		return go.transform;
	}

	private Transform PillSurface(Transform parent, string name, float x, float y, float w, float h, Color fill, Color border)
	{
		GameObject go = New(name, parent);
		Place(go, x, y, w, h);
		Image img = go.AddComponent<Image>();
		img.sprite = _pillFill;
		img.type = Image.Type.Sliced;
		img.color = fill;
		img.raycastTarget = false;
		if (border.a > 0.01f)
		{
			AddBorder(go.transform, _pillRing, border);
		}
		return go.transform;
	}

	private Image PaintPill(GameObject go, Color color, bool raycast)
	{
		Image img = go.AddComponent<Image>();
		img.sprite = _pillFill;
		img.type = Image.Type.Sliced;
		img.color = color;
		img.raycastTarget = raycast;
		return img;
	}

	private void AddPillBorder(Transform parent, Color color)
	{
		AddBorder(parent, _pillRing, color);
	}

	private static void AddBorder(Transform parent, Sprite ringSprite, Color color)
	{
		if (!ringSprite || color.a <= 0.01f)
		{
			return;
		}
		GameObject b = New("Border", parent);
		Stretch(b.GetComponent<RectTransform>(), 0f);
		Image img = b.AddComponent<Image>();
		img.sprite = ringSprite;
		img.type = Image.Type.Sliced;
		img.color = color;
		img.raycastTarget = false;
	}

	private Transform BadgePillSurface(Transform parent, string name, float x, float y, float w, float h, Color color)
	{
		GameObject go = New(name, parent);
		Place(go, x, y, w, h);
		PaintBadge(go, color);
		return go.transform;
	}

	private void PaintBadge(GameObject go, Color color)
	{
		Image img = go.AddComponent<Image>();
		img.sprite = _badgePill;
		img.type = Image.Type.Sliced;
		img.color = color;
		img.raycastTarget = false;
	}

	private Transform InteractiveCard(Transform parent, string name, float x, float y, float w, float h, Color fill, Color border, Action click, bool pillRadius)
	{
		GameObject go = New(name, parent);
		Place(go, x, y, w, h);
		Image img = go.AddComponent<Image>();
		img.sprite = pillRadius ? _pillFill : _cardFill;
		img.type = Image.Type.Sliced;
		img.color = fill;
		img.raycastTarget = true;
		if (border.a > 0.01f)
		{
			AddBorder(go.transform, pillRadius ? _pillRing : _cardRing, border);
		}
		Button btn = go.AddComponent<Button>();
		btn.targetGraphic = img;
		ColorBlock cb = btn.colors;
		cb.normalColor = Color.white;
		cb.highlightedColor = new Color(1.16f, 1.16f, 1.20f, 1f);
		cb.pressedColor = new Color(0.92f, 0.92f, 0.95f, 1f);
		cb.fadeDuration = 0.08f;
		btn.colors = cb;
		btn.onClick.AddListener((UnityAction)click);
		return go.transform;
	}

	private GameObject PillButton(Transform parent, string title, float x, float y, float w, float h, Action click, bool selected, Color accent)
	{
		Color fill = selected ? Color.Lerp(_well, accent, 0.34f) : _well;
		Color border = selected ? new Color(accent.r, accent.g, accent.b, 0.55f) : _line;
		Transform t = InteractiveCard(parent, "Btn-" + title, x, y, w, h, fill, border, click, pillRadius: true);
		Label(t, title, 6f, 0f, w - 12f, h, 12.5f, selected ? Color.white : Ink, bold: selected, center: true);
		return t.gameObject;
	}

	private TMP_InputField StyledInputField(Transform parent, float x, float y, float w, float h, string value, string placeholderText)
	{
		Transform box = PillSurface(parent, "SearchInput", x, y, w, h, _well, _line);
		GameObject go = box.gameObject;
		go.GetComponent<Image>().raycastTarget = true;
		TMP_InputField input = go.AddComponent<TMP_InputField>();
		Transform vp = Frame(box, "Text viewport", 10f, 5f, w - 20f, h - 10f, Color.clear);
		vp.gameObject.AddComponent<RectMask2D>();
		TMP_Text txt = Label(vp, "", 0f, 0f, w - 20f, h - 10f, 13.5f, Ink);
		txt.overflowMode = TextOverflowModes.Overflow;
		input.targetGraphic = go.GetComponent<Image>();
		input.textViewport = vp.GetComponent<RectTransform>();
		input.textComponent = txt;
		if (!string.IsNullOrEmpty(placeholderText))
		{
			TMP_Text ph = Label(vp, placeholderText, 0f, 0f, w - 20f, h - 10f, 12.5f, _dim);
			input.placeholder = ph;
		}
		input.lineType = TMP_InputField.LineType.SingleLine;
		input.characterLimit = 80;
		input.text = value ?? "";
		if (input.placeholder != null)
		{
			input.placeholder.gameObject.SetActive(string.IsNullOrEmpty(input.text));
		}
		return input;
	}

	private Transform ChannelScroll(Transform parent, float x, float y, float width, float height, float contentHeight, float restoreScrollY = 0f)
	{
		return ChannelScroll(parent, x, y, width, height, contentHeight, restoreScrollY, out _);
	}

	private Transform ChannelScroll(Transform parent, float x, float y, float width, float height, float contentHeight, float restoreScrollY, out ScrollRect scrollRect)
	{
		GameObject vp = New("Scroll viewport", parent);
		Place(vp, x, y, width, height);
		Paint(vp, new Color(1f, 1f, 1f, 0.002f), raycast: true, round: false);
		vp.AddComponent<RectMask2D>();
		ScrollRect sr = vp.AddComponent<ScrollRect>();
		sr.horizontal = false;
		sr.vertical = true;
		sr.movementType = ScrollRect.MovementType.Clamped;
		sr.scrollSensitivity = 38f;
		sr.viewport = vp.GetComponent<RectTransform>();
		GameObject content = New("Posts", vp.transform);
		Place(content, 0f, 0f, width, contentHeight);
		RectTransform contentRt = content.GetComponent<RectTransform>();
		sr.content = contentRt;
		float maxScroll = Math.Max(0f, contentHeight - height);
		float targetY = Math.Clamp(restoreScrollY, 0f, maxScroll);
		contentRt.anchoredPosition = new Vector2(0f, targetY);
		sr.verticalNormalizedPosition = (maxScroll > 0.5f) ? Math.Clamp(1f - targetY / maxScroll, 0f, 1f) : 1f;
		sr.velocity = Vector2.zero;
		scrollRect = sr;
		return content.transform;
	}

	// =========================================================================
	// CHANNEL STATE, ROUTING, LABELS & METADATA
	// =========================================================================

	private void SelectChannel(CommunityChannel channel)
	{
		_selectedChannel = channel;
		_channelEntry = "";
		_channelSearch = "";
		_channelBatch = 1;
		_unreadOnly = false;
		_openedBox = null;
		RenderChannels(preserveFeedScroll: false, preserveReaderScroll: false);
	}

	private void OpenChannelPost(Article post)
	{
		bool samePost = _channelEntry == post.Key;
		Plugin.Engine.ChannelRead(new Article[1] { post });
		_channelEntry = post.Key;
		_openedBox = null;
		RenderChannels(preserveFeedScroll: true, preserveReaderScroll: samePost);
	}

	private void SearchChannels(string query)
	{
		_channelSearch = (query ?? "").Trim();
		_channelBatch = 1;
		_channelEntry = "";
		RenderChannels(preserveFeedScroll: false, preserveReaderScroll: false);
	}

	private Article[] PostsFor(CommunityChannel id)
	{
		if (id == CommunityChannel.All)
		{
			return _channelPosts;
		}
		return _channelPosts.Where(post => WireEngine.ChannelOf(post) == id).ToArray();
	}

	private static bool MatchesChannelSearch(Article post, string query)
	{
		if (string.IsNullOrEmpty(query))
		{
			return true;
		}
		return (post.Title?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
			|| (post.Body?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
			|| (post.EditorialQuote?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
			|| WireEngine.BylineFor(post).Contains(query, StringComparison.OrdinalIgnoreCase);
	}

	private static string PostPreview(Article post)
	{
		string quote = post.EditorialQuote?.Trim() ?? "";
		if (quote.Length > 0)
		{
			return quote;
		}
		string title = post.Title ?? "";
		string[] lines = (post.Body ?? "")
			.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		string best = lines.FirstOrDefault(line =>
			!line.StartsWith("Комментарий в карьере", StringComparison.OrdinalIgnoreCase)
			&& !line.StartsWith("Career commentary", StringComparison.OrdinalIgnoreCase)
			&& !(line.Length < 26 && title.Contains(line, StringComparison.OrdinalIgnoreCase)));
		return best ?? lines.FirstOrDefault() ?? "";
	}

	private static string PostRubric(Article post, CommunityChannel ch)
	{
		if (ch == CommunityChannel.Chopper)
		{
			return "CHOPPER";
		}
		string key = post.Key ?? "";
		if (post.Market != null)
		{
			return MarketStatusLabel(post.Market);
		}
		if (post.BoxScore != null)
		{
			return (post.MatchEditorial?.Upset ?? false) ? Plugin.L("UPSET", "АПСЕТ") : Plugin.L("MATCH", "МАТЧ");
		}
		if (post.Evidence == "broadcast") return Plugin.L("LIVE", "ЭФИР");
		if (key.StartsWith("swiss:", StringComparison.Ordinal)) return Plugin.L("SWISS", "ШВЕЙЦАРКА");
		if (key.StartsWith("rank:", StringComparison.Ordinal)) return Plugin.L("RANKING", "РЕЙТИНГ");
		if (key.StartsWith("lineup:", StringComparison.Ordinal)) return Plugin.L("ROSTER", "СОСТАВ");
		if (key.StartsWith("winner:", StringComparison.Ordinal)) return Plugin.L("TROPHY", "ТРОФЕЙ");
		if (key.StartsWith("awards:", StringComparison.Ordinal)) return Plugin.L("AWARD", "ПРЕМИЯ");
		if (key.StartsWith("retired:", StringComparison.Ordinal)) return Plugin.L("RETIRED", "КАРЬЕРА");
		if (key.StartsWith("coach:", StringComparison.Ordinal)) return Plugin.L("COACH", "ТРЕНЕР");
		if (post.Evidence == "opinion")
		{
			return post.SenderKind switch
			{
				"streamer" => Plugin.L("STREAM", "ЭФИР"),
				"insider" => Plugin.L("INSIDER", "ИНСАЙД"),
				"creator" => Plugin.L("BREAKDOWN", "РАЗБОР"),
				_ => Plugin.L("OPINION", "МНЕНИЕ")
			};
		}
		return Plugin.L("NEWS", "НОВОСТЬ");
	}

	private static string MarketStatusLabel(MarketDetails m)
	{
		if (m == null) return Plugin.L("MARKET", "РЫНОК");
		return m.Status switch
		{
			"agreed" => m.Loan ? Plugin.L("LOAN AGREED", "АРЕНДА") : Plugin.L("AGREED", "СОГЛАСОВАНО"),
			"registered" => m.Loan ? Plugin.L("LOAN DEAL", "АРЕНДА") : Plugin.L("OFFICIAL", "ОФИЦИАЛЬНО"),
			"talks" => m.Loan ? Plugin.L("LOAN TALKS", "АРЕНДА") : Plugin.L("INSIDER", "ИНСАЙД"),
			"listed" => Plugin.L("LISTED", "ТРАНСФЕР"),
			"renewed" => Plugin.L("RENEWED", "ПРОДЛЕНИЕ"),
			"closed" => Plugin.L("CLOSED", "ЗАКРЫТО"),
			_ => Plugin.L("TRANSFER", "ТРАНСФЕР")
		};
	}

	private static Color PostRubricColor(Article post, Color fallback)
	{
		if (post.Market != null)
		{
			return post.Market.Status switch
			{
				"registered" => new Color32(74, 222, 128, 255),
				"agreed" => new Color32(250, 204, 21, 255),
				"talks" => new Color32(248, 113, 113, 255),
				_ => fallback
			};
		}
		if (post.MatchEditorial?.Upset ?? false)
		{
			return new Color32(251, 146, 60, 255);
		}
		return fallback;
	}

	private void RefreshRailBadges()
	{
		for (int i = 0; i < _railBadges.Length; i++)
		{
			TMP_Text txt = _railBadges[i];
			if ((bool)txt)
			{
				int count = _channelUnreadCounts[i];
				txt.transform.parent.gameObject.SetActive(count > 0);
				if (count > 0)
				{
					string s = BadgeText(count);
					txt.text = s;
					RectTransform rt = txt.transform.parent.GetComponent<RectTransform>();
					float bw = Math.Max(22f, 12f + s.Length * 6.5f);
					rt.sizeDelta = new Vector2(bw, 20f);
					RectTransform rowRt = rt.parent ? rt.parent.GetComponent<RectTransform>() : null;
					if ((bool)rowRt && rowRt.rect.width > 60f)
					{
						rt.anchoredPosition = new Vector2(rowRt.rect.width - 10f - bw, -19f);
					}
					RectTransform lblRt = txt.GetComponent<RectTransform>();
					if ((bool)lblRt)
					{
						lblRt.sizeDelta = new Vector2(bw, 20f);
					}
				}
			}
		}
	}

	private static string BadgeText(int count)
	{
		return (count <= 99) ? count.ToString() : "99+";
	}

	private static Color BadgeInk(Color color)
	{
		return (color.grayscale > 0.55f) ? (Color)new Color32(16, 20, 30, 255) : Color.white;
	}

	private Color ChannelColor(CommunityChannel channel)
	{
		return channel switch
		{
			CommunityChannel.Retake => new Color32(116, 146, 255, 255),   // Royal electric indigo (matches RETAKE logo)
			CommunityChannel.Cs2News => new Color32(247, 185, 36, 255),   // Official CS2 NEWS amber-gold
			CommunityChannel.Cs3News => new Color32(56, 152, 255, 255),   // Official CS3 NEWS vivid azure
			CommunityChannel.Chopper => new Color32(52, 211, 153, 255),   // Fresh emerald green (chopper:O)
			_ => _accent
		};
	}

	private static string ChannelName(CommunityChannel channel)
	{
		return channel switch
		{
			CommunityChannel.Retake => "RETAKE NEWS",
			CommunityChannel.Cs2News => "CS2 NEWS",
			CommunityChannel.Cs3News => "CS3 NEWS",
			CommunityChannel.Chopper => "chopper:O",
			_ => Plugin.L("All channels", "Все каналы")
		};
	}

	private static string ChannelHandle(CommunityChannel channel)
	{
		return channel switch
		{
			CommunityChannel.Retake => "@retakenews",
			CommunityChannel.Cs2News => "@newcsgo",
			CommunityChannel.Cs3News => "@cs3news",
			CommunityChannel.Chopper => "@chopperis",
			_ => Plugin.L("Live career feed", "Сводная лента")
		};
	}

	private static string ChannelSummary(CommunityChannel channel)
	{
		return channel switch
		{
			CommunityChannel.Retake => Plugin.L("Transfer insiders, rumours & analyst breakdowns", "Инсайды, трансферы и разборы аналитиков"),
			CommunityChannel.Cs2News => Plugin.L("Match reports, rankings, awards & roster updates", "Матчи, рейтинги, награды и составы"),
			CommunityChannel.Cs3News => Plugin.L("Tournament brackets, watch parties & streams", "Сетки турниров, эфиры и стримеры"),
			CommunityChannel.Chopper => Plugin.L("chopper:O personal channel · matches & notes", "Личный канал chopper:O · матчи и заметки"),
			_ => Plugin.L("All CS2 media channels from your career", "Все каналы и инсайды твоей карьеры")
		};
	}
}
