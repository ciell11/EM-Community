using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Core.Logging.Interpolation;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CS2Wire;

internal sealed partial class PressRoom
{
	private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();

	private readonly List<Sprite> _ownedSprites = new List<Sprite>();

	private Sprite _cardFill;

	private Sprite _cardRing;

	private Sprite _pillFill;

	private Sprite _pillRing;

	private Sprite _badgePill;

	private Sprite _circleSprite;

	private Color _pageBg;

	private Color _dim;

	private Color _eyebrowColor;

	private GameObject _authorBadge;

	private readonly Dictionary<string, Texture2D> _authorPortraits = new Dictionary<string, Texture2D>((IEqualityComparer<string>)(object)StringComparer.OrdinalIgnoreCase);

	private Article _openedBox;

	private readonly Dictionary<string, Article> _presentedMatches = new Dictionary<string, Article>((IEqualityComparer<string>)(object)StringComparer.Ordinal);

	private const int TopicsPerPage = 7;

	private int _topicFilter;

	private int _page;

	private int _renderedRevision;

	private string _topicKey = "";

	private string _entryKey = "";

	private string _query = "";

	private TMP_InputField _newsSearch;

	private const int Width = 1024;

	private const int Height = 600;

	private Color Ink = new Color32(239, 240, 245, 255);

	private GameObject _window;

	private GameObject _content;

	private GameObject _inboxButton;

	private Transform _surface;

	private Transform _inboxParent;

	private TMP_FontAsset _font;

	private TMP_FontAsset _fontBold;

	private TMP_FontAsset _cyrillic;

	private Font _systemFont;

	private Texture2D _texture;

	private Sprite _rounded;

	private Color _panel;

	private Color _card;

	private Color _well;

	private Color _line;

	private Color _muted;

	private Color _accent;

	private bool _russian;

	private bool _buttonRussian;

	private RectTransform _listViewport;

	private bool _listAdjusted;

	private float _listDelta;

	private float _nextAttach;

	private GameObject _storyCard;

	private RectTransform _storyViewport;

	private bool _storyAdjusted;

	private float _storyAppliedDelta;

	private System.IntPtr _lastLetter;

	private float _storyWidth;

	private float _storyViewportHeight;

	private bool _storyRussian;

	private Texture2D _posterGlow;

	private void MarketPoster(Transform root, Article article, StoryCard card, CardFigure hero, CardFigure[] figures, float width, float height, Color accent)
	{
		float num = Math.Min(width * 0.29f, height * 1.05f);
		float num2 = width - num - 35f;
		Paint(NewStrip(root, 12f, 13f, 3f, height - 26f), accent, raycast: false, round: false);
		FitLabel(root, card.Label, 25f, 10f, num2 - 15f, 22f, 13f, accent, bold: true);
		FitLabel(root, hero.Label, 25f, 33f, num2 - 15f, height * 0.25f, 43f, Ink, bold: true);
		string text = WireEngine.BylineFor(article);
		if (!string.IsNullOrEmpty(text))
		{
			float y = 34f + height * 0.25f;
			FitLabel(root, text, 25f, y, num2 - 15f, 19f, 13f, _muted, bold: true);
		}
		CardFigure[] array = figures.Where(figure => figure?.Kind == "team").Take(3).ToArray();
		if (array.Length != 0)
		{
			float num3 = Math.Min(53f, height * 0.27f);
			float num4 = (num2 - 12f) / (float)array.Length;
			float tileWidth = num4 - 5f;
			for (int i = 0; i < array.Length; i++)
			{
				CardFigure cardFigure = array[i];
				Transform transform = PosterPanel(root, "Club", 25f + (float)i * num4, height - num3 - 10f, tileWidth, num3, accent);
				LinkFigure(transform, cardFigure, tileWidth, num3);
				float iconSize = ((num4 >= 90f) ? Math.Min(34f, num3 - 10f) : 0f);
				if (iconSize > 0f)
				{
					Portrait(transform, cardFigure, 5f, (num3 - iconSize) * 0.5f, iconSize, iconSize);
				}
				float textX = iconSize + 9f;
				float rightPad = (Plugin.Core.CanOpen(cardFigure) && tileWidth >= 28f && num3 >= 19f) ? 20f : 6f;
				float labelW = Math.Max(20f, tileWidth - textX - rightPad);
				FitLabel(transform, cardFigure.Label, textX, 2f, labelW, num3 * 0.5f, 17f, Ink, bold: true);
				FitLabel(transform, cardFigure.Detail, textX, num3 * 0.49f, Math.Max(20f, tileWidth - textX - 6f), num3 * 0.45f, 11f, _muted);
			}
		}
		float x = width - num - 7f;
		float num7 = height - 16f;
		Transform transform2 = Frame(root, "Player portrait", x, 8f, num, num7, Color.Lerp(_well, accent, 0.16f));
		LinkFigure(transform2, hero, num, num7);
		Portrait(transform2, hero, 7f, 1f, num - 14f, num7 - 24f);
		FitLabel(transform2, hero.Detail, 8f, num7 - 24f, num - 16f, 23f, 13f, accent, bold: true, center: true);
	}

	private void DiscussionPoster(Transform root, Article article, StoryCard card, CardFigure hero, CardFigure[] figures, float width, float height, Color accent)
	{
		float num = Math.Min(width * 0.31f, height * 1.02f);
		float num2 = width - num - 56f;
		float titleH = Math.Min(68f, height * 0.31f);
		FitLabel(root, card.Label, 14f, 9f, num2, 20f, 13f, accent, bold: true);
		WrapFitLabel(root, article.Title, 14f, 29f, num2, titleH, 26f, 13f, Ink, bold: true);
		float bylineY = 32f + titleH;
		if (AuthorProfiles.Virtual(article))
		{
			AuthorRail(root, article, 14f, bylineY, num2, accent);
		}
		else
		{
			string text = WireEngine.BylineFor(article);
			string sub = string.IsNullOrEmpty(text) ? AuthorRoleLabel(article) : (text + "  ·  " + AuthorRoleLabel(article));
			FitLabel(root, sub, 14f, bylineY, num2, 22f, 13f, _muted);
		}
		float x = width - num - 14f;
		float num3 = height - 20f;
		Transform transform = Frame(root, "Story subject", x, 9f, num, num3, Color.Lerp(_well, accent, 0.16f));
		LinkFigure(transform, hero, num, num3);
		Portrait(transform, hero, 2f, 1f, num - 4f, num3 - 28f);
		FitLabel(transform, hero.Label, 4f, num3 - 27f, num - 8f, 24f, 15f, Ink, bold: true, center: true);
		CardFigure[] array = figures.Where(figure => figure != null && !ReferenceEquals(figure, hero) && figure != hero).Take(3).ToArray();
		if (array.Length != 0 && height >= 162f)
		{
			float num4 = num2 / (float)array.Length;
			float tileWidth = num4 - 5f;
			for (int i = 0; i < array.Length; i++)
			{
				CardFigure cardFigure = array[i];
				Transform transform2 = PosterPanel(root, "Context", 14f + num4 * (float)i, height - 55f, tileWidth, 43f, accent);
				LinkFigure(transform2, cardFigure, tileWidth, 43f);
				bool linked = Plugin.Core.CanOpen(cardFigure) && tileWidth >= 28f;
				float sidePad = linked ? 18f : 5f;
				float labelW = Math.Max(20f, tileWidth - sidePad * 2f);
				FitLabel(transform2, cardFigure.Label, sidePad, 1f, labelW, 22f, 16f, Ink, bold: true, center: true);
				FitLabel(transform2, cardFigure.Detail, 5f, 22f, Math.Max(20f, tileWidth - 10f), 18f, 11f, _muted, bold: false, center: true);
			}
		}
	}

	private GameObject NewStrip(Transform root, float x, float y, float width, float height)
	{
		GameObject gameObject = New("Editorial accent", root);
		Place(gameObject, x, y, width, height);
		return gameObject;
	}

	private void WrapFitLabel(Transform root, string text, float x, float y, float w, float h, float maxSize, float minSize, Color ink, bool bold = false)
	{
		TMP_Text label = Label(root, text, x, y, w, h, maxSize, ink, bold, center: false, wrap: true, top: true);
		label.fontSizeMin = Math.Min(minSize, maxSize);
		label.fontSizeMax = maxSize;
		label.enableAutoSizing = true;
	}

	private static string AuthorRoleLabel(Article article)
	{
		string name = AuthorProfiles.Name(article);
		if (name == "Bleh")
		{
			return Plugin.L("Sudhen Wahengbam · caster", "Судхен Вахенгбам · комментатор");
		}
		return article?.SenderKind switch
		{
			"insider" => Plugin.L("Market reporting", "Трансферный рынок"),
			"streamer" => Plugin.L("In-career stream", "Эфир в карьере"),
			"creator" => Plugin.L("Video breakdown", "Видеоразбор"),
			"media" => Plugin.L("Editorial desk", "Редакция"),
			_ => Plugin.L("Analysis", "Аналитика")
		};
	}

	private void RefreshAuthorBadge(Article article)
	{
		if (!AuthorProfiles.Virtual(article))
		{
			return;
		}
		GameObject senderPhoto = Plugin.Core.SenderPhoto;
		if ((bool)senderPhoto && senderPhoto.activeInHierarchy)
		{
			RectTransform component = senderPhoto.GetComponent<RectTransform>();
			if ((bool)component && !(component.rect.width < 12f) && !(component.rect.height < 12f))
			{
				_authorBadge = New("EM Community sender identity", component);
				Stretch(_authorBadge.GetComponent<RectTransform>(), 2f);
				_authorBadge.transform.SetAsLastSibling();
				DrawAuthor(_authorBadge, AuthorProfiles.Name(article), component.rect.width - 4f, component.rect.height - 4f);
			}
		}
	}

	private void AuthorRail(Transform root, Article article, float x, float y, float width, Color accent)
	{
		if (!(width < 115f))
		{
			GameObject gameObject = New("Contributor mark", root);
			Place(gameObject, x, y, 23f, 23f);
			string text = AuthorProfiles.Name(article);
			DrawAuthor(gameObject, text, 23f, 23f);
			string roleText = AuthorRoleLabel(article);
			FitLabel(root, text + "  ·  " + roleText, x + 30f, y, width - 30f, 23f, 13f, accent, bold: true);
		}
	}

	private void DrawAuthor(GameObject node, string name, float width, float height, bool showFullPortrait = false)
	{
		Color color = AuthorProfiles.ColorFor(name);
		Paint(node, showFullPortrait ? Color.Lerp(_well, color, 0.2f) : color, raycast: false);
		Texture2D texture2D = AuthorPortrait(name, showFullPortrait);
		if ((bool)texture2D)
		{
			GameObject gameObject = New("Contributor portrait", node.transform);
			float num = (float)texture2D.width / (float)texture2D.height;
			if (showFullPortrait)
			{
				float num2 = Math.Min(height - 2f, (width - 2f) / num);
				float num3 = num2 * num;
				Place(gameObject, (width - num3) * 0.5f, height - num2 - 1f, num3, num2);
			}
			else
			{
				Stretch(gameObject.GetComponent<RectTransform>(), 2f);
			}
			RawImage rawImage = gameObject.AddComponent<RawImage>();
			rawImage.texture = texture2D;
			rawImage.raycastTarget = false;
			if (!showFullPortrait && num > 1.05f)
			{
				float num4 = 1f / num;
				rawImage.uvRect = new Rect((1f - num4) * 0.5f, 0f, num4, 1f);
			}
			else if (!showFullPortrait && num < 0.95f)
			{
				rawImage.uvRect = new Rect(0f, 1f - num, 1f, num);
			}
		}
		else
		{
			FitLabel(node.transform, AuthorProfiles.Mark(name), 1f, 0f, width - 2f, height, Math.Min(20f, width * 0.43f), Color.white, bold: true, center: true);
		}
	}

	private Texture2D AuthorPortrait(string name, bool preferBody = false)
	{
		name = AuthorProfiles.Canonical(name);
		string cacheKey = preferBody ? (name + ":body") : name;
		if (_authorPortraits.TryGetValue(cacheKey, out Texture2D result))
		{
			return result;
		}
		Texture2D texture2D = null;
		try
		{
			string file = AuthorProfiles.PortraitFile(name);
			if (file.Length != 0)
			{
				texture2D = LoadGamePortrait(file, preferBody);
			}
			if (!texture2D)
			{
				using Stream stream = typeof(AuthorProfiles).Assembly.GetManifestResourceStream("emwire.author." + AuthorProfiles.Slug(name) + ".png");
				if (stream != null && stream.Length > 0 && stream.Length <= 1048576)
				{
					texture2D = Decode(ReadResource(stream), readable: false);
				}
			}
		}
		catch (System.Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			if ((bool)texture2D)
			{
				UnityEngine.Object.Destroy(texture2D);
			}
			Plugin.Logger.LogDebug($"EM Community contributor portrait {name}: {ex.Message}");
			return null;
		}
		_authorPortraits[cacheKey] = texture2D;
		return texture2D;
	}

	private static Texture2D LoadGamePortrait(string file, bool preferBody)
	{
		string root = Path.Combine(Paths.BepInExRootPath, "emskin", "swap");
		if (preferBody)
		{
			Texture2D body = LoadMaskedPortrait(Path.Combine(root, "bodies"), file);
			if ((bool)body)
			{
				return body;
			}
		}
		return LoadMaskedPortrait(Path.Combine(root, "heads"), file);
	}

	private static Texture2D LoadMaskedPortrait(string directory, string file)
	{
		string colorPath = Path.Combine(directory, file);
		string alphaPath = Path.ChangeExtension(colorPath, ".a.png");
		if (!File.Exists(colorPath) || !File.Exists(alphaPath))
		{
			return null;
		}
		Texture2D colorTex = Decode(File.ReadAllBytes(colorPath), readable: true);
		Texture2D alphaTex = null;
		bool success = false;
		try
		{
			alphaTex = Decode(File.ReadAllBytes(alphaPath), readable: true);
			if (!colorTex || !alphaTex || colorTex.width != alphaTex.width || colorTex.height != alphaTex.height)
			{
				return null;
			}
			Color32[] pixels = colorTex.GetPixels32();
			Color32[] mask = alphaTex.GetPixels32();
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i].a = mask[i].r;
			}
			colorTex.SetPixels32(pixels);
			colorTex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
			success = true;
			return colorTex;
		}
		finally
		{
			if ((bool)alphaTex)
			{
				UnityEngine.Object.Destroy(alphaTex);
			}
			if (!success && (bool)colorTex)
			{
				UnityEngine.Object.Destroy(colorTex);
			}
		}
	}

	private static byte[] ReadResource(Stream stream)
	{
		byte[] array = new byte[stream.Length];
		int read;
		for (int i = 0; i < array.Length; i += read)
		{
			read = stream.Read(array, i, array.Length - i);
			if (read == 0)
			{
				return null;
			}
		}
		return array;
	}

	private static Texture2D Decode(byte[] bytes, bool readable)
	{
		if (bytes == null)
		{
			return null;
		}
		Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false);
		if (!tex.LoadImage(bytes, !readable))
		{
			UnityEngine.Object.Destroy(tex);
			return null;
		}
		if (!readable || tex.format == TextureFormat.RGBA32)
		{
			return tex;
		}
		Texture2D rgba = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, mipChain: false);
		rgba.SetPixels32(tex.GetPixels32());
		rgba.Apply();
		UnityEngine.Object.Destroy(tex);
		return rgba;
	}

	private Article DisplayArticle(Article article)
	{
		if (article == null || article.BoxScore != null || string.IsNullOrEmpty(article.Key) || !article.Key.StartsWith("match:", StringComparison.Ordinal))
		{
			return article;
		}
		if (_presentedMatches.TryGetValue(article.Key, out Article result))
		{
			return result;
		}
		if (_presentedMatches.Count >= 24)
		{
			_presentedMatches.Clear();
		}
		return _presentedMatches[article.Key] = WireEngine.MatchPresentation(article);
	}

	private static CardFigure TournamentLink(Article article)
	{
		if (article == null)
		{
			return null;
		}
		string text = article.TournamentId;
		if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(article.Key) && article.Key.StartsWith("winner:", StringComparison.Ordinal))
		{
			text = article.Key.Substring("winner:".Length);
		}
		string tName = !string.IsNullOrEmpty(text)
			? ChunkedStorage<DataTournaments, DataTournament>.Get(text)?.Name
			: null;
		if (string.IsNullOrWhiteSpace(tName))
		{
			tName = Plugin.L("Tournament", "Турнир");
		}
		CardFigure cardFigure = new CardFigure(tName, "", text, "tournament");
		if (!Plugin.Core.CanOpen(cardFigure))
		{
			return null;
		}
		return cardFigure;
	}

	private void LinkFigure(Transform tile, CardFigure figure, float width, float height)
	{
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Expected O, but got Unknown
		if (!Plugin.Core.CanOpen(figure) || width < 28f || height < 19f)
		{
			return;
		}
		Image component = tile.GetComponent<Image>();
		if ((bool)component)
		{
			component.raycastTarget = true;
			Button button = tile.gameObject.AddComponent<Button>();
			button.targetGraphic = component;
			button.onClick.AddListener((UnityAction)(Action)delegate
			{
				OpenFigure(figure);
			});
			Label(tile, "↗", width - 18f, 1f, 14f, Math.Min(height - 2f, 16f), 10f, _muted, bold: false, center: true);
		}
	}

	private void OpenFigure(CardFigure figure)
	{
		try
		{
			HideChannels();
			Hide();
			ClearStoryCard();
			Plugin.Core.Open(figure);
		}
		catch (System.Exception ex)
		{
			Plugin.Logger.LogWarning($"EM Community open {figure?.Kind} {figure?.Id}: {ex.GetBaseException().Message}");
		}
	}

	private void OpenBoxScore(Article article)
	{
		_openedBox = article;
		if ((bool)_window && _window.activeSelf)
		{
			Render();
		}
		else
		{
			Build();
		}
	}

	private void RenderBoxScore(Transform root, Article article)
	{
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Expected O, but got Unknown
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b3: Expected O, but got Unknown
		//IL_018b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0196: Expected O, but got Unknown
		SeriesBoxScore boxScore = article?.BoxScore;
		if (boxScore == null || boxScore.Winner == null || boxScore.Loser == null)
		{
			_openedBox = null;
			RenderNewsroom(root);
			return;
		}
		Label(root, Plugin.L("Match stats", "Таблица матча"), 20f, 12f, 530f, 40f, 29f, Ink, bold: true);
		Button(root, Plugin.L("Back to news", "К новостям"), 621f, 17f, 150f, 30f, (Action)delegate
		{
			_openedBox = null;
			Render();
		});
		Button(root, "×", 785f, 17f, 32f, 30f, new Action(Hide));
		Rule(root, 20f, 57f, 798f);
		FitLabel(root, $"{boxScore.Winner.Name}   {boxScore.Result}   {boxScore.Loser.Name}", 20f, 69f, 570f, 37f, 25f, Ink, bold: true);
		CardFigure tournament = TournamentLink(article);
		if ((object)tournament != null)
		{
			Button(root, Plugin.L("Tournament ↗", "Турнир ↗"), 680f, 74f, 137f, 27f, (Action)delegate
			{
				OpenFigure(tournament);
			});
		}
		ScoreColumn(root, boxScore.Winner, 20f);
		ScoreColumn(root, boxScore.Loser, 425f);
		Label(root, Plugin.L("K–D: kills and deaths   ·   +/–: kill differential   ·   ADR: average damage per round", "K–D — убийства и смерти   ·   +/– — разница K–D   ·   ADR — средний урон за раунд"), 22f, 447f, 792f, 23f, 13f, _muted);
	}

	private void ScoreColumn(Transform root, ScoreTeam data, float x)
	{
		Transform transform = Frame(root, "Team scorecard", x, 118f, 393f, 316f, _card);
		Transform transform2 = PosterPanel(transform, "Team link", 8f, 8f, 377f, 31f, _accent);
		CardFigure figure = new CardFigure(data.Name, "", data.Id, "team");
		LinkFigure(transform2, figure, 377f, 31f);
		FitLabel(transform2, data.Name, 10f, 1f, 330f, 28f, 19f, Ink, bold: true);
		Label(transform, Plugin.L("Player", "Игрок"), 18f, 48f, 141f, 20f, 12f, _muted);
		Label(transform, "K–D", 158f, 48f, 86f, 20f, 12f, _muted, bold: false, center: true);
		Label(transform, "+/–", 245f, 48f, 53f, 20f, 12f, _muted, bold: false, center: true);
		Label(transform, "ADR", 305f, 48f, 69f, 20f, 12f, _muted, bold: false, center: true);
		ScorePlayer[] players = data.Players ?? Array.Empty<ScorePlayer>();
		if (players.Length == 0)
		{
			Label(transform, Plugin.L("Individual stats unavailable.", "Индивидуальная статистика недоступна."), 16f, 81f, 353f, 28f, 14f, _muted);
		}
		int num = ((players.Length > 5) ? 31 : 41);
		for (int i = 0; i < Math.Min(7, players.Length); i++)
		{
			ScorePlayer scorePlayer = players[i];
			if (scorePlayer == null)
			{
				continue;
			}
			Transform transform3 = PosterPanel(transform, "Player score row", 8f, 75 + i * (num + 2), 377f, num, _accent);
			LinkFigure(transform3, new CardFigure(scorePlayer.Name, "", scorePlayer.Id), 377f, num);
			FitLabel(transform3, scorePlayer.Name, 10f, 0f, 141f, num, 16f, Ink, bold: true);
			Label(transform3, $"{scorePlayer.Kills}–{scorePlayer.Deaths}", 150f, 0f, 86f, num, 15f, Ink, bold: false, center: true);
			Label(transform3, $"{scorePlayer.Kills - scorePlayer.Deaths:+0;-0;0}", 237f, 0f, 53f, num, 14f, (scorePlayer.Kills >= scorePlayer.Deaths) ? _accent : _muted, bold: false, center: true);
			Label(transform3, $"{scorePlayer.Adr:F1}", 297f, 0f, 62f, num, 14f, Ink, bold: false, center: true);
		}
	}

	private void BroadcastPoster(Transform root, StoryCard card, CardFigure[] hosts, float width, float height, Color accent)
	{
		FitLabel(root, card.Label, 14f, 9f, width - 28f, 17f, 12f, accent, bold: true);
		FitLabel(root, card.Title, 14f, 25f, width - 28f, 32f, 28f, Ink, bold: true);
		Frame(root, "Broadcast separator", 14f, 58f, width - 28f, 1.5f, Color.Lerp(_line, accent, 0.55f));
		float num = (width - 28f - 10f) * 0.5f;
		float num2 = Math.Max(60f, height - 64f - 10f);
		for (int i = 0; i < hosts.Length; i++)
		{
			CardFigure cardFigure = hosts[i];
			if (cardFigure == null)
			{
				continue;
			}
			Color hostAccent = Color.Lerp(accent, AuthorProfiles.ColorFor(cardFigure.Id), 0.48f);
			float x = 14f + (float)i * (num + 10f);
			Transform transform = PillSurface(root, "Broadcast host", x, 64f, num, num2, Color.Lerp(_card, hostAccent, 0.14f), new Color(hostAccent.r, hostAccent.g, hostAccent.b, 0.28f));
			float portraitW = Math.Min(num * 0.42f, num2 * 0.88f);
			DataPlayer gamePlayer = Plugin.Engine.SpotlightPlayer(cardFigure.Id);
			if (gamePlayer != null && !string.IsNullOrEmpty(gamePlayer.Id))
			{
				CardFigure playerFig = new CardFigure(cardFigure.Label, cardFigure.Detail, gamePlayer.Id, "player");
				LinkFigure(transform, playerFig, num, num2);
				Transform pWell = PillSurface(transform, "Host portrait well", 6f, 6f, portraitW, num2 - 12f, Color.Lerp(_well, hostAccent, 0.16f), Color.clear);
				Portrait(pWell, playerFig, 2f, 2f, portraitW - 4f, num2 - 16f);
			}
			else
			{
				Transform pWell = PillSurface(transform, "Host portrait well", 6f, 6f, portraitW, num2 - 12f, Color.Lerp(_well, hostAccent, 0.16f), Color.clear);
				pWell.gameObject.AddComponent<RectMask2D>();
				GameObject gameObject = New("Game host portrait", pWell);
				Stretch(gameObject.GetComponent<RectTransform>(), 2f);
				DrawAuthor(gameObject, cardFigure.Id, portraitW - 4f, num2 - 16f, showFullPortrait: true);
			}
			float num4 = portraitW + 16f;
			float w = Math.Max(20f, num - num4 - 16f);
			float labelH = Math.Min(26f, num2 * 0.36f);
			FitLabel(transform, cardFigure.Label, num4, num2 * 0.22f, w, labelH, 21f, Ink, bold: true);
			FitLabel(transform, cardFigure.Detail, num4, num2 * 0.56f, w, Math.Min(20f, num2 * 0.32f), 13f, _muted);
		}
	}

	private void SwissPoster(Transform root, Article article, StoryCard card, CardFigure[] figures, float width, float height, Color accent)
	{
		int num = ((AuthorProfiles.Virtual(article) && height >= 196f) ? 30 : 0);
		FitLabel(root, card.Label, 15f, 10f, width - 30f, 18f, 12f, accent, bold: true);
		string header = card.Subtitle;
		if (!string.IsNullOrEmpty(article.Key) && article.Key.StartsWith("reaction:", StringComparison.Ordinal))
		{
			string tournamentName = string.IsNullOrEmpty(article.TournamentId)
				? null
				: ChunkedStorage<DataTournaments, DataTournament>.Get(article.TournamentId)?.Name;
			header = !string.IsNullOrEmpty(tournamentName) ? tournamentName : Plugin.L("Swiss stage", "Швейцарская стадия");
		}
		FitLabel(root, header, 15f, 28f, width - 30f, 33f, 26f, Ink, bold: true);
		float tileY = 65f;
		float tileH = height - tileY - 11f - (float)num;
		float num2 = Math.Clamp(width * 0.2f, 95f, 190f);
		float clubWidth = (width - 30f - num2 - 14f) * 0.5f;
		Club(figures[0], 15f);
		Transform root2 = PosterPanel(root, "Series record", 15f + clubWidth + 7f, tileY, num2, tileH, accent);
		FitLabel(root2, figures[1].Label, 4f, tileH * 0.1f, num2 - 8f, tileH * 0.59f, 36f, accent, bold: true, center: true);
		FitLabel(root2, Plugin.L("Series record", "Серии"), 4f, tileH * 0.68f, num2 - 8f, 16f, 12f, _muted, bold: false, center: true);
		Club(figures[2], 15f + clubWidth + num2 + 14f);
		if (num > 0)
		{
			AuthorRail(root, article, 15f, height - 31f, width - 30f, accent);
		}
		[CompilerGenerated]
		void Club(CardFigure team, float x)
		{
			Transform transform = PosterPanel(root, "Team", x, tileY, clubWidth, tileH, accent);
			LinkFigure(transform, team, clubWidth, tileH);
			float num3 = Math.Min(clubWidth * 0.4f, tileH * 0.62f);
			Portrait(transform, team, 8f, (tileH - num3) / 2f, num3, num3);
			FitLabel(transform, team.Label, num3 + 12f, tileH * 0.2f, clubWidth - num3 - 19f, 25f, 20f, Ink, bold: true);
			FitLabel(transform, team.Detail, num3 + 12f, tileH * 0.6f, clubWidth - num3 - 19f, 16f, 12f, _muted);
		}
	}

	private void OpenNewsroom()
	{
		if ((bool)_window && _window.activeSelf)
		{
			Hide();
			return;
		}
		_openedBox = null;
		Article article = Plugin.Engine.SelectedLetter(Plugin.Core.SelectedEmail);
		if (article != null)
		{
			_topicKey = WireEngine.TopicKey(article);
			_entryKey = article.Key;
			_topicFilter = (_page = 0);
			_query = "";
		}
		Build();
		Plugin.Logger.LogInfo("EM Community newsroom opened.");
	}

	private void RenderNewsroom(Transform root)
	{
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Expected O, but got Unknown
		//IL_0165: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Expected O, but got Unknown
		//IL_020a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0215: Expected O, but got Unknown
		//IL_0439: Unknown result type (might be due to invalid IL or missing references)
		//IL_0443: Expected O, but got Unknown
		//IL_0542: Unknown result type (might be due to invalid IL or missing references)
		//IL_054d: Expected O, but got Unknown
		//IL_057d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0588: Expected O, but got Unknown
		_renderedRevision = Plugin.Engine.Revision;
		Label(root, Plugin.L("EM Community", "EM Community"), 21f, 10f, 440f, 48f, 32f, Ink, bold: true);
		Button(root, "×", 966f, 16f, 35f, 32f, new Action(Hide));
		Rule(root, 21f, 59f, 980f);
		string[] array = new string[5]
		{
			Plugin.L("All", "Все"),
			Plugin.L("My club", "Мой клуб"),
			Plugin.L("Events", "Турниры"),
			Plugin.L("Market", "Рынок"),
			Plugin.L("Awards", "Награды")
		};
		Transform parent = Frame(root, "Mail views", 21f, 70f, 505f, 35f, _well);
		for (int i = 0; i < array.Length; i++)
		{
			int filter = i;
			Button(parent, array[i], 2 + i * 101, 2f, 99f, 31f, (Action)delegate
			{
				_topicFilter = filter;
				_page = 0;
				_topicKey = (_entryKey = "");
				Render();
			}, _topicFilter == i);
		}
		_newsSearch = InputField(root, 690f, 70f, 221f, 35f, _query, multiline: false, 80, Plugin.L("Player, team or author", "Игрок, клуб или автор"));
		TMP_InputField input = _newsSearch;
		input.onSubmit.AddListener((Action<string>)Search);
		Button(root, Plugin.L("Find", "Найти"), 920f, 70f, 81f, 35f, (Action)delegate
		{
			Search(input.text);
		});
		Article[] array2 = Plugin.Engine.NewsroomTopics(_topicFilter, _query);
		int num = System.Array.FindIndex<Article>(array2, (Predicate<Article>)((Article a) => WireEngine.TopicKey(a) == _topicKey));
		if (num >= 0)
		{
			_page = num / 7;
		}
		int num2 = Math.Max(1, (array2.Length + 7 - 1) / 7);
		_page = Math.Clamp(_page, 0, num2 - 1);
		Transform parent2 = Frame(root, "Headlines", 21f, 116f, 315f, 465f, _card);
		if (array2.Length == 0)
		{
			Label(parent2, Plugin.L("No stories in this view.", "Здесь пока нет новостей."), 14f, 18f, 255f, 32f, 15f, _muted);
			return;
		}
		Article article = ((num >= 0) ? array2[num] : array2[_page * 7]);
		_topicKey = WireEngine.TopicKey(article);
		Article[] array3 = Plugin.Engine.ReadTopic(_topicKey);
		Article article2 = Enumerable.FirstOrDefault<Article>((System.Collections.Generic.IEnumerable<Article>)array3, (Func<Article, bool>)((Article a) => a.Key == _entryKey)) ?? article;
		_entryKey = article2.Key;
		Article[] array4 = Enumerable.ToArray<Article>(Enumerable.Take<Article>(Enumerable.Skip<Article>((System.Collections.Generic.IEnumerable<Article>)array2, _page * 7), 7));
		for (int num3 = 0; num3 < array4.Length; num3++)
		{
			Article item = array4[num3];
			string key = WireEngine.TopicKey(item);
			bool flag = key == _topicKey;
			Transform parent3 = Clickable(parent2, "Story", 7f, 7 + num3 * 60, 301f, 56f, flag ? Color.Lerp(_well, _accent, 0.25f) : _card, (Action)delegate
			{
				_topicKey = key;
				_entryKey = item.Key;
				Render();
			});
			if (flag)
			{
				Frame(parent3, "Selection", 0f, 5f, 3f, 46f, _accent);
			}
			Label(parent3, WireEngine.BylineFor(item) + "  ·  " + DateShort(item.Day), 10f, 2f, 277f, 17f, 11f, _muted);
			Label(parent3, item.Title, 10f, 20f, 278f, 34f, 14f, Ink, flag, center: false, wrap: true, top: true);
		}
		if (num2 > 1)
		{
			if (_page > 0)
			{
				Button(parent2, "‹", 9f, 431f, 34f, 27f, (Action)delegate
				{
					ChangePage(-1);
				});
			}
			if (_page + 1 < num2)
			{
				Button(parent2, "›", 271f, 431f, 34f, 27f, (Action)delegate
				{
					ChangePage(1);
				});
			}
			Label(parent2, $"{_page + 1} / {num2}", 67f, 431f, 179f, 27f, 12f, _muted, bold: false, center: true);
		}
		Transform reader = Frame(root, "Story reader", 349f, 116f, 652f, 465f, _card);
		Reader(reader, DisplayArticle(article2), array3);
		void Search(string value)
		{
			_query = (value ?? "").Trim();
			_topicKey = (_entryKey = "");
			_page = 0;
			Render();
		}
	}

	private void ChangePage(int delta)
	{
		_page += delta;
		_topicKey = (_entryKey = "");
		Render();
	}

	private void Reader(Transform reader, Article article, Article[] entries)
	{
		//IL_0180: Unknown result type (might be due to invalid IL or missing references)
		//IL_018b: Expected O, but got Unknown
		//IL_01d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dc: Expected O, but got Unknown
		//IL_0683: Unknown result type (might be due to invalid IL or missing references)
		//IL_068e: Expected O, but got Unknown
		//IL_06cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_06d7: Expected O, but got Unknown
		//IL_0538: Unknown result type (might be due to invalid IL or missing references)
		//IL_0542: Expected O, but got Unknown
		string value = WireEngine.BylineFor(article);
		if (AuthorProfiles.Virtual(article))
		{
			GameObject gameObject = New("Sender", reader);
			Place(gameObject, 13f, 12f, 32f, 32f);
			DrawAuthor(gameObject, AuthorProfiles.Name(article), 32f, 32f);
		}
		int num = (AuthorProfiles.Virtual(article) ? 54 : 14);
		Label(reader, value, num, 9f, 295f, 21f, 16f, Ink, bold: true);
		Label(reader, DateShort(article.Day) + "  ·  " + WireEngine.EvidenceLabel(WireEngine.EvidenceFor(article)), num, 29f, 515 - num, 17f, 12f, _muted);
		Label(reader, article.Title, 14f, 51f, 622f, 48f, 21f, Ink, bold: true, center: false, wrap: true, top: true);
		if (article.BoxScore != null)
		{
			Button(reader, Plugin.L("Match stats", "Таблица матча"), 396f, 100f, 120f, 22f, (Action)delegate
			{
				OpenBoxScore(article);
			});
		}
		CardFigure tournament = TournamentLink(article);
		if ((object)tournament != null)
		{
			Button(reader, Plugin.L("Tournament ↗", "Турнир ↗"), 529f, 100f, 110f, 22f, (Action)delegate
			{
				OpenFigure(tournament);
			});
		}
		Rule(reader, 13f, 125f, 626f);
		Transform transform = Frame(reader, "Article scroll", 14f, 132f, 624f, 291f, _well);
		transform.gameObject.GetComponent<Image>().raycastTarget = true;
		transform.gameObject.AddComponent<RectMask2D>();
		ScrollRect scrollRect = transform.gameObject.AddComponent<ScrollRect>();
		scrollRect.horizontal = false;
		scrollRect.vertical = true;
		scrollRect.movementType = ScrollRect.MovementType.Clamped;
		scrollRect.scrollSensitivity = 27f;
		scrollRect.viewport = transform.GetComponent<RectTransform>();
		GameObject gameObject2 = New("Article content", transform);
		string bodyText = article.Body ?? "";
		TMP_Text tMP_Text = Label(gameObject2.transform, bodyText, 12f, 9f, 595f, 190f, 15f, Ink, bold: false, center: false, wrap: true, top: true);
		tMP_Text.overflowMode = TextOverflowModes.Overflow;
		float num2 = Math.Max(55f, tMP_Text.GetPreferredValues(bodyText, 595f, 0f).y + 10f);
		tMP_Text.GetComponent<RectTransform>().sizeDelta = new Vector2(595f, num2);
		float num3 = num2 + 20f;
		StoryCard card = article.Card;
		CardFigure[] array = card?.Figures?.Take(5).ToArray();
		if (array != null && array.Length > 0)
		{
			float num4 = 596f / (float)array.Length;
			for (int num5 = 0; num5 < array.Length; num5++)
			{
				CardFigure cardFigure = array[num5];
				if (cardFigure == null)
				{
					continue;
				}
				Transform transform2 = PosterPanel(gameObject2.transform, "Fact", 11f + (float)num5 * num4, num3, num4 - 4f, 52f, _accent);
				LinkFigure(transform2, cardFigure, num4 - 4f, 52f);
				FitLabel(transform2, cardFigure.Label ?? "", 4f, 2f, num4 - 12f, 25f, 16f, Ink, bold: true, center: true);
				FitLabel(transform2, cardFigure.Detail ?? "", 4f, 28f, num4 - 12f, 18f, 12f, _muted, bold: false, center: true);
			}
			num3 += 61f;
		}
		int index = Array.FindIndex(entries, e => e.Key == article.Key);
		if (entries.Length > 1)
		{
			Label(gameObject2.transform, Plugin.L("STORY TIMELINE", "ХРОНОЛОГИЯ"), 12f, num3, 593f, 23f, 12f, _muted, bold: true);
			num3 += 28f;
			int windowSize = 16;
			int start = 0;
			if (entries.Length > windowSize)
			{
				int focus = index >= 0 ? index : (entries.Length - 1);
				start = Math.Clamp(focus - windowSize / 2, 0, entries.Length - windowSize);
			}
			int count = Math.Min(windowSize, entries.Length - start);
			for (int t = 0; t < count; t++)
			{
				Article item = entries[start + t];
				bool flag = item.Key == article.Key;
				Transform parent = Clickable(gameObject2.transform, "Timeline entry", 10f, num3, 596f, 47f, flag ? Color.Lerp(_card, _accent, 0.25f) : _card, (Action)delegate
				{
					_entryKey = item.Key;
					Render();
				});
				Label(parent, DateShort(item.Day) + "  ·  " + WireEngine.EvidenceLabel(WireEngine.EvidenceFor(item)), 8f, 1f, 575f, 16f, 11f, _muted);
				Label(parent, item.Title ?? "", 8f, 18f, 575f, 24f, 13f, Ink, flag);
				num3 += 51f;
			}
		}
		Place(gameObject2, 0f, 0f, 624f, Math.Max(291f, num3 + 4f));
		scrollRect.content = gameObject2.GetComponent<RectTransform>();
		scrollRect.verticalNormalizedPosition = 1f;
		if (index > 0)
		{
			Button(reader, "‹", 14f, 429f, 31f, 27f, (Action)delegate
			{
				Navigate(entries[index - 1]);
			});
		}
		if (index >= 0 && index < entries.Length - 1)
		{
			Button(reader, "›", 51f, 429f, 31f, 27f, (Action)delegate
			{
				Navigate(entries[index + 1]);
			});
		}
		if (entries.Length > 1)
		{
			Label(reader, $"{Math.Max(0, index) + 1} / {entries.Length}", 90f, 429f, 110f, 27f, 12f, _muted);
		}
	}

	private void Navigate(Article article)
	{
		_entryKey = article.Key;
		Render();
	}

	private static string DateShort(int day)
	{
		if (day <= 0 || day >= System.DateTime.MaxValue.Ticks / 864000000000L)
		{
			return "";
		}
		return new System.DateTime(day * 864000000000L).ToString("dd.MM.yy");
	}

	internal void Attach()
	{
		//IL_01f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0204: Expected O, but got Unknown
		if (Time.unscaledTime < _nextAttach)
		{
			return;
		}
		_nextAttach = Time.unscaledTime + 0.3f;
		GameObject gameObject = Plugin.Core.InboxButtonParent();
		InboxWindow vanillaInbox = Plugin.VanillaInbox;
		Transform transform = (((bool)gameObject && gameObject.activeInHierarchy) ? gameObject.transform : (((bool)vanillaInbox && vanillaInbox.IsShown && vanillaInbox.gameObject.activeInHierarchy) ? (vanillaInbox._overview ? vanillaInbox._overview.transform : vanillaInbox.transform) : null));
		RefreshStoryCard(gameObject ? Plugin.Core.BodyView : null);
		if (!transform && (bool)_window && _window.activeSelf)
		{
			Hide();
		}
		if (transform == _inboxParent && ((bool)_inboxButton || !transform) && _buttonRussian == Plugin.Russian)
		{
			return;
		}
		if ((bool)_inboxButton)
		{
			Discard(_inboxButton);
		}
		Hide();
		ReleaseFooter();
		_inboxParent = transform;
		_buttonRussian = Plugin.Russian;
		if (!transform)
		{
			return;
		}
		ReadTheme();
		GameObject gameObject2 = (gameObject ? Plugin.Core.ListView : vanillaInbox._listScroll?.gameObject);
		if ((bool)gameObject2)
		{
			_listViewport = gameObject2.GetComponent<RectTransform>();
			if ((bool)_listViewport)
			{
				_listDelta = 38f;
				_listViewport.offsetMin += new Vector2(0f, _listDelta);
				_listAdjusted = true;
			}
		}
		_inboxButton = Button(transform, Plugin.L("EM Community", "EM Community"), 0f, 0f, 139f, 28f, new Action(OpenNewsroom), selected: true);
		RectTransform component = _inboxButton.GetComponent<RectTransform>();
		Vector2 vector = (component.pivot = Vector2.zero);
		Vector2 anchorMin = (component.anchorMax = vector);
		component.anchorMin = anchorMin;
		component.anchoredPosition = new Vector2(14f, 8f);
		_inboxButton.AddComponent<LayoutElement>().ignoreLayout = true;
		Plugin.Logger.LogInfo("EM Community newsroom attached to Inbox.");
	}

	internal void Suspend()
	{
		Hide();
		ClearStoryCard();
		if ((bool)_inboxButton)
		{
			Discard(_inboxButton);
		}
		ReleaseFooter();
		_inboxParent = null;
	}

	internal void Hide()
	{
		if ((bool)_window && _window.activeSelf)
		{
			_window.SetActive(value: false);
		}
	}

	internal void Reset()
	{
		Hide();
		ClearStoryCard();
		_openedBox = null;
		_presentedMatches.Clear();
		_topicKey = (_entryKey = (_query = ""));
		_topicFilter = (_page = 0);
	}

	internal void Refresh()
	{
		if ((bool)_window && _window.activeSelf)
		{
			if (Plugin.Russian != _russian)
			{
				Build();
			}
			else if (_openedBox == null && Plugin.Engine.Revision != _renderedRevision && (!_newsSearch || !_newsSearch.isFocused))
			{
				Render();
			}
		}
	}

	private void ReadTheme()
	{
		_pageBg = Plugin.Core.ThemeColor("get_Page", new Color32(16, 18, 28, 255));
		_panel = Plugin.Core.ThemeColor("get_PanelBg", new Color32(25, 29, 40, 255));
		_card = Plugin.Core.ThemeColor("get_Card", new Color32(28, 33, 46, 255));
		_well = Plugin.Core.ThemeColor("get_Well", new Color32(16, 19, 27, 255));
		_line = Plugin.Core.ThemeColor("get_CardLine", new Color32(150, 165, 200, 44));
		_muted = Plugin.Core.ThemeColor("get_SoftText", new Color32(168, 179, 198, 255));
		_dim = Plugin.Core.ThemeColor("get_DimText", new Color32(118, 129, 150, 255));
		_accent = Plugin.Core.ThemeColor("CareerAccent", new Color32(140, 145, 255, 255));
		_eyebrowColor = Plugin.Core.ThemeColor("ButtonLight", new Color32(215, 222, 255, 255));
		Ink = Plugin.Core.TextColor(new Color32(243, 245, 250, 255));
		_font = Plugin.Core.Font(Plugin.Russian);
		_fontBold = Plugin.Core.BoldFont(Plugin.Russian);
		if (!_font || (Plugin.Russian && !_font.HasCharacter('Я', searchFallbacks: true, tryAddCharacter: false)))
		{
			if (!_cyrillic)
			{
				_systemFont = CreateFallbackOsFont();
				if ((bool)_systemFont)
				{
					_cyrillic = TMP_FontAsset.CreateFontAsset(_systemFont);
				}
			}
			if ((bool)_cyrillic)
			{
				_font = _cyrillic;
				_fontBold = _cyrillic;
			}
		}
		if (!_fontBold || (Plugin.Russian && !_fontBold.HasCharacter('Я', searchFallbacks: true, tryAddCharacter: false)))
		{
			_fontBold = _font;
		}
		EnsureUiSprites();
	}

	private void EnsureUiSprites()
	{
		if ((bool)_cardFill)
		{
			return;
		}
		_cardFill = BuildSdfSprite(64, 14f, 0f, 28f);
		_cardRing = BuildSdfSprite(64, 14f, 1.35f, 28f);
		_pillFill = BuildSdfSprite(48, 10f, 0f, 20f);
		_pillRing = BuildSdfSprite(48, 10f, 1.25f, 20f);
		_badgePill = BuildSdfSprite(36, 17f, 0f, 17f);
		_circleSprite = BuildCircleSprite(64);
		_rounded = _pillFill;
	}

	private Sprite BuildSdfSprite(int size, float radius, float strokeWidth, float border)
	{
		Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
		tex.wrapMode = TextureWrapMode.Clamp;
		tex.filterMode = FilterMode.Bilinear;
		Color32[] px = new Color32[size * size];
		float half = size * 0.5f;
		float box = half - radius - 0.5f;
		for (int y = 0; y < size; y++)
		{
			float dy = Math.Abs((y + 0.5f) - half) - box;
			for (int x = 0; x < size; x++)
			{
				float dx = Math.Abs((x + 0.5f) - half) - box;
				float ox = Math.Max(dx, 0f);
				float oy = Math.Max(dy, 0f);
				float dist = Mathf.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(dx, dy), 0f) - radius;
				float alpha = (strokeWidth <= 0f)
					? Mathf.Clamp01(0.5f - dist)
					: Mathf.Clamp01(0.5f - dist) * Mathf.Clamp01(dist + strokeWidth + 0.5f);
				px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
			}
		}
		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
		_ownedTextures.Add(tex);
		_ownedSprites.Add(sp);
		return sp;
	}

	private Sprite BuildCircleSprite(int size)
	{
		Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
		tex.wrapMode = TextureWrapMode.Clamp;
		tex.filterMode = FilterMode.Bilinear;
		Color32[] px = new Color32[size * size];
		float half = size * 0.5f;
		float rad = half - 1f;
		for (int y = 0; y < size; y++)
		{
			float dy = (y + 0.5f) - half;
			for (int x = 0; x < size; x++)
			{
				float dx = (x + 0.5f) - half;
				float dist = Mathf.Sqrt(dx * dx + dy * dy) - rad;
				float alpha = Mathf.Clamp01(0.5f - dist);
				px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
			}
		}
		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
		_ownedTextures.Add(tex);
		_ownedSprites.Add(sp);
		return sp;
	}

	private static Font CreateFallbackOsFont()
	{
		try
		{
			Font font = Font.CreateDynamicFontFromOSFont(new string[5] { "Arial", "Segoe UI", "DejaVu Sans", "Liberation Sans", "Noto Sans" }, 20);
			if ((bool)font)
			{
				return font;
			}
		}
		catch
		{
		}
		try
		{
			return Font.CreateDynamicFontFromOSFont("Arial", 20);
		}
		catch
		{
			return null;
		}
	}

	private void ReleaseFooter()
	{
		if ((bool)_listViewport && _listAdjusted)
		{
			_listViewport.offsetMin -= new Vector2(0f, _listDelta);
		}
		_listAdjusted = false;
		_listDelta = 0f;
		_listViewport = null;
	}

	private void Build()
	{
		GameObject gameObject = Plugin.Core.Pane;
		if (!gameObject || !gameObject.activeInHierarchy)
		{
			gameObject = Plugin.Core.InboxRoot();
		}
		if ((!gameObject || !gameObject.activeInHierarchy) && (bool)Plugin.VanillaInbox)
		{
			gameObject = Plugin.VanillaInbox._emailView?.gameObject;
		}
		if (!gameObject || !gameObject.activeInHierarchy)
		{
			gameObject = _inboxParent?.gameObject;
		}
		if ((bool)gameObject)
		{
			Discard(_window);
			ReadTheme();
			_russian = Plugin.Russian;
			_window = New("EM Community Mail", gameObject.transform);
			Stretch(_window.GetComponent<RectTransform>(), 0f);
			Paint(_window, _panel, raycast: true, round: false);
			GameObject gameObject2 = New("Frame", _window.transform);
			RectTransform component = gameObject2.GetComponent<RectTransform>();
			Vector2 vector = (component.pivot = new Vector2(0.5f, 0.5f));
			Vector2 anchorMin = (component.anchorMax = vector);
			component.anchorMin = anchorMin;
			component.sizeDelta = new Vector2(1024f, 600f);
			RectTransform hostRect = gameObject.GetComponent<RectTransform>();
			float scale = ((bool)hostRect && hostRect.rect.width > 10f && hostRect.rect.height > 10f)
				? Math.Clamp(Math.Min(hostRect.rect.width / 1024f, hostRect.rect.height / 600f), 0.35f, 1f)
				: 1f;
			gameObject2.transform.localScale = Vector3.one * scale;
			Paint(gameObject2, _line, raycast: true);
			_surface = Frame(gameObject2.transform, "Desk", 1f, 1f, 1022f, 598f, _panel);
			Render();
		}
	}

	private void Render()
	{
		if (!_surface)
		{
			return;
		}
		Discard(_content);
		_content = New("Content", _surface);
		Stretch(_content.GetComponent<RectTransform>(), 0f);
		Transform transform = _content.transform;
		if (_openedBox != null)
		{
			GameObject gameObject = New("Match details", transform);
			Place(gameObject, 92f, 55f, 840f, 490f);
			RenderBoxScore(gameObject.transform, _openedBox);
		}
		else
		{
			RenderNewsroom(transform);
		}
	}

	private TMP_InputField InputField(Transform parent, float x, float y, float w, float h, string value, bool multiline, int limit, string placeholderText = null)
	{
		Transform transform = Frame(parent, "Input", x, y, w, h, _well);
		GameObject gameObject = transform.gameObject;
		gameObject.GetComponent<Image>().raycastTarget = true;
		TMP_InputField tMP_InputField = gameObject.AddComponent<TMP_InputField>();
		Transform transform2 = Frame(transform, "Text viewport", 10f, 7f, w - 20f, h - 14f, Color.clear);
		transform2.gameObject.AddComponent<RectMask2D>();
		TMP_Text tMP_Text = Label(transform2, "", 0f, 0f, w - 20f, h - 14f, 16f, Ink, bold: false, center: false, multiline, multiline);
		tMP_Text.overflowMode = TextOverflowModes.Overflow;
		tMP_InputField.targetGraphic = gameObject.GetComponent<Image>();
		tMP_InputField.textViewport = transform2.GetComponent<RectTransform>();
		tMP_InputField.textComponent = tMP_Text;
		if (!string.IsNullOrEmpty(placeholderText))
		{
			TMP_Text placeholder = Label(transform2, placeholderText, 0f, 0f, w - 20f, h - 14f, 13f, _muted);
			tMP_InputField.placeholder = placeholder;
		}
		tMP_InputField.lineType = (multiline ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine);
		tMP_InputField.characterLimit = limit;
		tMP_InputField.text = value ?? "";
		if (tMP_InputField.placeholder != null)
		{
			tMP_InputField.placeholder.gameObject.SetActive(string.IsNullOrEmpty(tMP_InputField.text));
		}
		return tMP_InputField;
	}

	private void Rule(Transform root, float x, float y, float width)
	{
		Frame(root, "Divider", x, y, width, 1f, _line);
	}

	private Transform Frame(Transform parent, string name, float x, float y, float w, float h, Color color)
	{
		GameObject gameObject = New(name, parent);
		Place(gameObject, x, y, w, h);
		Paint(gameObject, color, raycast: false);
		return gameObject.transform;
	}

	private Transform Clickable(Transform parent, string name, float x, float y, float w, float h, Color color, Action action)
	{
		GameObject gameObject = New(name, parent);
		Place(gameObject, x, y, w, h);
		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = Paint(gameObject, color, raycast: true);
		button.onClick.AddListener(action);
		return gameObject.transform;
	}

	private GameObject Button(Transform parent, string title, float x, float y, float w, float h, Action action, bool selected = false)
	{
		Color color = (selected ? Color.Lerp(_card, _accent, 0.65f) : _well);
		Transform transform = Clickable(parent, title, x, y, w, h, color, action);
		Label(transform, title, 4f, 0f, w - 8f, h, 13f, Ink, selected, center: true);
		return transform.gameObject;
	}

	private TMP_Text Label(Transform parent, string value, float x, float y, float w, float h, float size, Color color, bool bold = false, bool center = false, bool wrap = false, bool top = false)
	{
		// Include "GridLabel" so iamgri's default SkipObjectsNamed never rescales our typography after render
		GameObject gameObject = New("EMText · GridLabel", parent);
		Place(gameObject, x, y, w, h);
		TMP_Text tMP_Text = gameObject.AddComponent<TextMeshProUGUI>();
		TMP_FontAsset chosenFont = (bold && (bool)_fontBold) ? _fontBold : _font;
		if ((bool)chosenFont)
		{
			tMP_Text.font = chosenFont;
		}
		tMP_Text.fontSize = size;
		tMP_Text.fontStyle = (bold && (!(bool)_fontBold || _fontBold == _font)) ? FontStyles.Bold : FontStyles.Normal;
		tMP_Text.color = color;
		tMP_Text.text = value ?? "";
		tMP_Text.richText = false;
		tMP_Text.alignment = (center ? TextAlignmentOptions.Center : (top ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft));
		tMP_Text.enableWordWrapping = wrap;
		tMP_Text.overflowMode = TextOverflowModes.Ellipsis;
		tMP_Text.raycastTarget = false;
		return tMP_Text;
	}

	private Image Paint(GameObject go, Color color, bool raycast, bool round = true)
	{
		Image image = go.AddComponent<Image>();
		if (round && (bool)_rounded)
		{
			image.sprite = _rounded;
			image.type = Image.Type.Sliced;
		}
		image.color = color;
		image.raycastTarget = raycast;
		return image;
	}

	private static GameObject New(string name, Transform parent)
	{
		GameObject gameObject = new GameObject(name, Il2CppType.Of<RectTransform>());
		if ((bool)parent)
		{
			gameObject.transform.SetParent(parent, worldPositionStays: false);
		}
		return gameObject;
	}

	private static void Place(GameObject go, float x, float y, float w, float h)
	{
		RectTransform component = go.GetComponent<RectTransform>();
		Vector2 vector = (component.pivot = new Vector2(0f, 1f));
		Vector2 anchorMin = (component.anchorMax = vector);
		component.anchorMin = anchorMin;
		component.anchoredPosition = new Vector2(x, 0f - y);
		component.sizeDelta = new Vector2(w, h);
	}

	private static void Stretch(RectTransform rect, float inset)
	{
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = new Vector2(inset, inset);
		rect.offsetMax = new Vector2(0f - inset, 0f - inset);
	}

	private static void Discard(GameObject go)
	{
		if ((bool)go)
		{
			go.SetActive(value: false);
			UnityEngine.Object.Destroy(go);
		}
	}

	internal void Dispose()
	{
		SuspendChannels();
		ReleaseFooter();
		ClearStoryCard();
		Discard(_window);
		_window = null;
		_content = null;
		_surface = null;
		Discard(_inboxButton);
		_inboxButton = null;
		_inboxParent = null;
		_openedBox = null;
		_presentedMatches.Clear();
		foreach (Texture2D tex in _authorPortraits.Values)
		{
			if ((bool)tex)
			{
				UnityEngine.Object.Destroy(tex);
			}
		}
		_authorPortraits.Clear();
		foreach (Sprite sp in _ownedSprites)
		{
			if ((bool)sp)
			{
				UnityEngine.Object.Destroy(sp);
			}
		}
		_ownedSprites.Clear();
		foreach (Texture2D tex in _ownedTextures)
		{
			if ((bool)tex)
			{
				UnityEngine.Object.Destroy(tex);
			}
		}
		_ownedTextures.Clear();
		_cardFill = null;
		_cardRing = null;
		_pillFill = null;
		_pillRing = null;
		_badgePill = null;
		_circleSprite = null;
		_rounded = null;
		if ((bool)_texture)
		{
			UnityEngine.Object.Destroy(_texture);
			_texture = null;
		}
		if ((bool)_posterGlow)
		{
			UnityEngine.Object.Destroy(_posterGlow);
			_posterGlow = null;
		}
		if ((bool)_cyrillic)
		{
			UnityEngine.Object.Destroy(_cyrillic);
			_cyrillic = null;
		}
		if ((bool)_systemFont)
		{
			UnityEngine.Object.Destroy(_systemFont);
			_systemFont = null;
		}
		_font = null;
		_fontBold = null;
	}

	internal void ClearStoryCard()
	{
		if ((bool)_storyViewport && _storyAdjusted)
		{
			_storyViewport.offsetMax += new Vector2(0f, _storyAppliedDelta);
		}
		_storyAdjusted = false;
		_storyAppliedDelta = 0f;
		Discard(_authorBadge);
		_authorBadge = null;
		Discard(_storyCard);
		_storyCard = null;
		_storyViewport = null;
		_lastLetter = System.IntPtr.Zero;
	}

	private void RefreshStoryCard(GameObject view)
	{
		if (!view || !view.activeInHierarchy)
		{
			if ((bool)_storyCard || _storyAdjusted || _lastLetter != System.IntPtr.Zero)
			{
				ClearStoryCard();
			}
			return;
		}
		RectTransform component = view.GetComponent<RectTransform>();
		if (!component)
		{
			return;
		}
		DataEmail selectedEmail = Plugin.Core.SelectedEmail;
		System.IntPtr intPtr = selectedEmail?.Pointer ?? System.IntPtr.Zero;
		float width = component.rect.width;
		float fullHeight = component.rect.height + ((_storyAdjusted && _storyViewport == component) ? _storyAppliedDelta : 0f);
		if (_lastLetter == intPtr
			&& _storyViewport == component
			&& _storyRussian == Plugin.Russian
			&& Math.Abs(_storyWidth - width) <= 1f
			&& Math.Abs(_storyViewportHeight - fullHeight) <= 1f
			&& ((_storyAdjusted && (bool)_storyCard) || (!_storyAdjusted && !_storyCard)))
		{
			return;
		}
		ClearStoryCard();
		_lastLetter = intPtr;
		_storyViewport = component;
		_storyWidth = width;
		_storyViewportHeight = fullHeight;
		_storyRussian = Plugin.Russian;
		Article article = DisplayArticle(Plugin.Engine.SelectedLetter(selectedEmail));
		if (article != null)
		{
			ReadTheme();
		}
		RefreshAuthorBadge(article);
		if (width < 330f || fullHeight < 230f)
		{
			return;
		}
		StoryCard storyCard = article?.Card;
		if ((object)storyCard == null)
		{
			return;
		}
		storyCard = storyCard with
		{
			Label = (storyCard.Label ?? "").Replace("CS FIRE", "EM Community", StringComparison.OrdinalIgnoreCase).Replace("CS2 WIRE", "EM Community", StringComparison.OrdinalIgnoreCase).Replace("em wire", "EM Community", StringComparison.OrdinalIgnoreCase),
			Title = storyCard.Title ?? "",
			Subtitle = (storyCard.Subtitle ?? "").Split('\n')[0]
		};
		float num2 = Math.Min(19f, width * 0.035f);
		float num3 = width - 2f * num2;
		float num4 = Math.Clamp(fullHeight * 0.47f, 132f, 252f);
		Transform parentTransform = component.parent;
		RectTransform component2 = parentTransform ? parentTransform.GetComponent<RectTransform>() : null;
		if (!component2)
		{
			return;
		}
		Vector3 position = new Vector3(component.rect.xMin, component.rect.yMax, 0f);
		Vector3 vector = component2.InverseTransformPoint(component.TransformPoint(position));
		float x = vector.x - component2.rect.xMin + num2;
		float y = component2.rect.yMax - vector.y + 4f;
		_storyCard = New("EM Community editorial card", component2);
		CardFigure tournament = TournamentLink(article);
		bool hasButtons = article.BoxScore != null || tournament != null;
		int buttonBarHeight = hasButtons ? 32 : 0;
		Place(_storyCard, x, y, num3, num4 + (float)buttonBarHeight);
		Color color = _accent;
		if (!string.IsNullOrEmpty(article.ReportTeam))
		{
			DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(article.ReportTeam);
			string hex = dataTeam?.HexColor?.Trim();
			if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex.StartsWith('#') ? hex : ("#" + hex), out Color color2) && color2.a > 0.9f)
			{
				color = Color.Lerp(_accent, color2, 0.48f);
			}
		}
		Color accent = Color.Lerp(color, Ink, 0.45f);
		Paint(_storyCard, Color.Lerp(_panel, _line, 0.33f), raycast: false);
		GameObject gameObject = New("Editorial surface", _storyCard.transform);
		Place(gameObject, 1f, 1f, num3 - 2f, num4 - 2f);
		Color color3 = Color.Lerp(_well, _panel, 0.36f);
		Paint(gameObject, color3, raycast: false);
		AddGlow(gameObject.transform, color, num3 - 2f, num4 - 2f);
		CardFigure[] array = storyCard.Figures ?? Array.Empty<CardFigure>();
		CardFigure cardFigure = array.FirstOrDefault(f => f != null && !string.IsNullOrEmpty(f.Id) && (f.Kind == "player" || f.Kind == "coach"));
		bool isSwiss = ((article.Key != null && article.Key.StartsWith("swiss:", StringComparison.Ordinal))
			|| (article.Thread != null && article.Thread.StartsWith("swiss:", StringComparison.Ordinal)))
			&& array.Length == 3 && array[0]?.Kind == "team" && array[2]?.Kind == "team";
		if (article.Evidence == "broadcast" && array.Length == 2)
		{
			BroadcastPoster(gameObject.transform, storyCard, array, num3, num4, accent);
		}
		else if (cardFigure != null && num3 >= 390f && article.Market != null && article.Evidence != "opinion")
		{
			MarketPoster(gameObject.transform, article, storyCard, cardFigure, array, num3, num4, accent);
		}
		else if (cardFigure != null && num3 >= 390f && article.Evidence == "opinion" && !isSwiss)
		{
			DiscussionPoster(gameObject.transform, article, storyCard, cardFigure, array, num3, num4, accent);
		}
		else if (isSwiss)
		{
			SwissPoster(gameObject.transform, article, storyCard, array, num3, num4, accent);
		}
		else if (array.Length < 5 && cardFigure != null && num3 >= 350f)
		{
			Hero(gameObject.transform, storyCard, cardFigure, array, num3, num4, accent, article);
		}
		else if (array.Length >= 3 && array.All(f => f != null && f.Kind == "team"))
		{
			Standings(gameObject.transform, storyCard, array, num3, num4, accent);
		}
		else if (array.Length == 3 && string.IsNullOrEmpty(array[1]?.Id) && array[0]?.Kind == "team" && array[2]?.Kind == "team")
		{
			Scoreboard(gameObject.transform, storyCard, array, num3, num4, accent);
		}
		else
		{
			LineupPoster(gameObject.transform, storyCard, array, num3, num4, accent);
		}
		if (hasButtons)
		{
			float pad = 12f;
			float gap = 8f;
			float available = Math.Max(120f, num3 - pad * 2f);
			if (tournament != null && article.BoxScore != null)
			{
				float w1 = Math.Min(130f, (available - gap) * 0.43f);
				float w2 = Math.Min(172f, available - gap - w1);
				Button(_storyCard.transform, Plugin.L("Tournament ↗", "Турнир ↗"), pad, num4 + 2f, w1, 25f, (Action)delegate
				{
					OpenFigure(tournament);
				});
				Button(_storyCard.transform, Plugin.L("Full match stats", "Таблица матча"), pad + w1 + gap, num4 + 2f, w2, 25f, (Action)delegate
				{
					OpenBoxScore(article);
				}, selected: true);
			}
			else if (tournament != null)
			{
				Button(_storyCard.transform, Plugin.L("Tournament ↗", "Турнир ↗"), pad, num4 + 2f, Math.Min(130f, available), 25f, (Action)delegate
				{
					OpenFigure(tournament);
				});
			}
			else if (article.BoxScore != null)
			{
				Button(_storyCard.transform, Plugin.L("Full match stats", "Таблица матча"), pad, num4 + 2f, Math.Min(172f, available), 25f, (Action)delegate
				{
					OpenBoxScore(article);
				}, selected: true);
			}
		}
		_storyAppliedDelta = num4 + (float)buttonBarHeight + 12f;
		component.offsetMax -= new Vector2(0f, _storyAppliedDelta);
		_storyAdjusted = true;
	}

	private void AddGlow(Transform target, Color accent, float width, float height)
	{
		if (!_posterGlow)
		{
			_posterGlow = new Texture2D(32, 32, TextureFormat.RGBA32, mipChain: false);
			_posterGlow.wrapMode = TextureWrapMode.Clamp;
			Color32[] array = new Color32[1024];
			for (int i = 0; i < 32; i++)
			{
				for (int j = 0; j < 32; j++)
				{
					float num = Vector2.Distance(new Vector2((float)j / 31f, (float)i / 31f), new Vector2(0.76f, 0.59f));
					float num2 = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(num * 2f));
					array[i * 32 + j] = new Color32(255, 255, 255, (byte)(num2 * 255f));
				}
			}
			_posterGlow.SetPixels32(array);
			_posterGlow.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		}
		GameObject gameObject = New("Club colour wash", target);
		Place(gameObject, 3f, 3f, width - 6f, height - 6f);
		RawImage rawImage = gameObject.AddComponent<RawImage>();
		rawImage.texture = _posterGlow;
		rawImage.color = new Color(accent.r, accent.g, accent.b, 0.29f);
		rawImage.raycastTarget = false;
	}

	private void Hero(Transform root, StoryCard card, CardFigure hero, CardFigure[] figures, float w, float h, Color accent, Article article)
	{
		float num = Math.Min(w * 0.39f, h * 1.45f);
		float num2 = w - num - 51f;
		float num3 = Math.Min(57f, h * 0.22f);
		string cardTitle = card.Title ?? "";
		string heroLabel = hero.Label ?? "";
		string text = (cardTitle.Equals(heroLabel, StringComparison.OrdinalIgnoreCase) ? heroLabel : cardTitle);
		Label(root, (card.Label ?? "").ToUpperInvariant(), 17f, 13f, num2, 18f, 12f, accent, bold: true);
		FitLabel(root, text, 17f, 34f, num2, num3, 41f, Ink, bold: true);
		Label(root, card.Subtitle ?? "", 17f, 36f + num3, num2, 32f, 13f, _muted, bold: false, center: false, wrap: true, top: true);
		float num4 = Math.Max(66f + num3, h * 0.49f);
		if (num4 < h - 28f)
		{
			Frame(root, "Story divider", 17f, num4, num2, 1f, Color.Lerp(_line, accent, 0.52f));
			CardFigure[] array = figures.Where(f => f != null && (object)f != hero).Take(3).ToArray();
			float num5 = (num2 + 6f) / (float)Math.Max(2, array.Length);
			for (int num6 = 0; num6 < array.Length; num6++)
			{
				float x = 17f + (float)num6 * num5;
				CardFigure cardFigure = array[num6];
				float num7 = num5 - 7f;
				int num8 = ((h >= 205f && AuthorProfiles.Virtual(article)) ? 43 : 12);
				float num9 = Math.Min(56f, h - num4 - (float)num8);
				Transform transform = PosterPanel(root, "Fact", x, num4 + 7f, num7, num9, accent);
				LinkFigure(transform, cardFigure, num7, num9);
				int num10 = ((cardFigure.Kind == "team" && num7 >= 90f) ? 28 : 0);
				if (num10 > 0)
				{
					Portrait(transform, cardFigure, 6f, 6f, num10, Math.Min(30f, num9 - 7f));
				}
				FitLabel(transform, cardFigure.Label, num10 + 9, 2f, num7 - (float)num10 - 16f, 22f, 18f, accent, bold: true);
				if (num9 > 38f)
				{
					FitLabel(transform, cardFigure.Detail, num10 + 9, 24f, num7 - (float)num10 - 16f, 17f, 11f, _muted);
				}
			}
		}
		if (h >= 205f && AuthorProfiles.Virtual(article))
		{
			AuthorRail(root, article, 17f, h - 34f, num2, accent);
		}
		float x2 = w - num - 17f;
		float num11 = h - 43f;
		Transform transform2 = PosterPanel(root, "Portrait bay", x2, 8f, num, h - 19f, accent);
		Portrait(transform2, hero, 6f, 4f, num - 12f, num11 - 8f);
		LinkFigure(transform2, hero, num, h - 19f);
		Frame(root, "Portrait baseline", x2, h - 35f, num, 1f, Color.Lerp(_line, accent, 0.56f));
		FitLabel(root, hero.Detail, x2, h - 33f, num, 24f, 18f, accent, bold: true, center: true);
	}

	private Transform PosterPanel(Transform root, string name, float x, float y, float width, float height, Color accent)
	{
		GameObject gameObject = New(name, root);
		Place(gameObject, x, y, width, height);
		Paint(gameObject, Color.Lerp(_card, accent, 0.13f), raycast: false);
		return gameObject.transform;
	}

	private void Standings(Transform root, StoryCard card, CardFigure[] rows, float w, float h, Color accent)
	{
		float num = Math.Clamp(w * 0.39f, 132f, 360f);
		Label(root, card.Label, 17f, 13f, num - 18f, 18f, 12f, accent, bold: true);
		FitLabel(root, card.Title, 17f, 36f, num - 18f, 44f, 38f, Ink, bold: true);
		FitLabel(root, card.Subtitle, 17f, 82f, num - 18f, 23f, 16f, _muted);
		int num2 = Math.Min(5, rows.Length);
		float num3 = (h - 25f) / (float)num2;
		for (int i = 0; i < num2; i++)
		{
			CardFigure cardFigure = rows[i];
			if (cardFigure == null)
			{
				continue;
			}
			Transform transform = PosterPanel(root, "Ranking row", num + 13f, 12f + (float)i * num3, w - num - 29f, num3 - 4f, accent);
			LinkFigure(transform, cardFigure, w - num - 29f, num3 - 4f);
			float num4 = Math.Min(31f, num3 - 8f);
			Portrait(transform, cardFigure, 10f, 2f, num4, num4);
			FitLabel(transform, cardFigure.Label, num4 + 22f, 1f, w - num - num4 - 111f, num3 - 4f, 18f, Ink, bold: true);
			FitLabel(transform, cardFigure.Detail, w - num - 94f, 1f, 55f, num3 - 4f, 15f, accent, bold: true, center: true);
		}
	}

	private void Scoreboard(Transform root, StoryCard card, CardFigure[] figures, float w, float h, Color accent)
	{
		Label(root, card.Label, 17f, 11f, w - 34f, 17f, 12f, accent, bold: true);
		FitLabel(root, card.Title, 17f, 29f, w - 34f, 31f, 28f, Ink, bold: true);
		float num = Math.Clamp(h - 111f, 30f, 95f);
		float num2 = Math.Max(61f, h * 0.37f);
		Transform transform = PosterPanel(root, "Home team", w * 0.23f - num / 2f, num2, num, num, accent);
		Transform transform2 = PosterPanel(root, "Away team", w * 0.77f - num / 2f, num2, num, num, accent);
		Portrait(transform, figures[0], 3f, 3f, num - 6f, num - 6f);
		Portrait(transform2, figures[2], 3f, 3f, num - 6f, num - 6f);
		LinkFigure(transform, figures[0], num, num);
		LinkFigure(transform2, figures[2], num, num);
		FitLabel(root, figures[1].Label, w * 0.31f, num2, w * 0.38f, num, 61f, accent, bold: true, center: true);
		float y = Math.Min(num2 + num + 1f, h - 23f);
		FitLabel(root, figures[0].Label, 12f, y, w * 0.43f - 12f, 20f, 17f, Ink, bold: true, center: true);
		FitLabel(root, figures[2].Label, w * 0.57f, y, w * 0.43f - 12f, 20f, 17f, Ink, bold: true, center: true);
	}

	private void LineupPoster(Transform root, StoryCard card, CardFigure[] figures, float w, float h, Color accent)
	{
		Label(root, card.Label, 17f, 11f, w - 34f, 18f, 12f, accent, bold: true);
		FitLabel(root, card.Title, 17f, 30f, w - 34f, 36f, 32f, Ink, bold: true);
		if (h >= 144f)
		{
			FitLabel(root, card.Subtitle, 17f, 66f, w - 34f, 19f, 13.5f, _muted);
		}
		int num = Math.Min(5, figures.Length);
		if (num == 0)
		{
			return;
		}
		float gap = 7f;
		float tileW = (w - 34f - gap * (num - 1)) / (float)num;
		float tileY = 88f;
		float tileH = Math.Max(48f, h - tileY - 11f);
		for (int i = 0; i < num; i++)
		{
			float tileX = 17f + (float)i * (tileW + gap);
			CardFigure cardFigure = figures[i];
			if (cardFigure == null)
			{
				continue;
			}
			bool isStatCard = string.IsNullOrEmpty(cardFigure.Id);
			Transform tile = PillSurface(root, isStatCard ? "Stat tile" : "Lineup panel", tileX, tileY, tileW, tileH, Color.Lerp(_card, accent, isStatCard ? 0.16f : 0.12f), new Color(accent.r, accent.g, accent.b, isStatCard ? 0.28f : 0.20f));
			if (isStatCard)
			{
				// Centered broadcast KPI tile — no empty portrait gap!
				float barW = Math.Min(38f, tileW * 0.30f);
				BadgePillSurface(tile, "KPI bar", (tileW - barW) * 0.5f, 11f, barW, 3f, accent);
				float valH = Math.Max(30f, tileH * 0.46f);
				FitLabel(tile, cardFigure.Label ?? "", 8f, tileH * 0.22f, tileW - 16f, valH, 36f, Color.white, bold: true, center: true);
				if (!string.IsNullOrWhiteSpace(cardFigure.Detail))
				{
					FitLabel(tile, cardFigure.Detail, 8f, tileH - 28f, tileW - 16f, 18f, 12f, _muted, bold: false, center: true);
				}
			}
			else
			{
				LinkFigure(tile, cardFigure, tileW, tileH);
				float railH = 34f;
				if (h >= 156f && tileH > railH + 14f)
				{
					Portrait(tile, cardFigure, 6f, 4f, tileW - 12f, tileH - railH - 6f);
				}
				Transform rail = PillSurface(tile, "Name rail", 2f, tileH - railH - 2f, tileW - 4f, railH, Color.Lerp(_panel, accent, 0.22f), Color.clear);
				FitLabel(rail, cardFigure.Label, 4f, 2f, tileW - 12f, 18f, 14f, Ink, bold: true, center: true);
				FitLabel(rail, cardFigure.Detail, 4f, 19f, tileW - 12f, 13f, 10.5f, _muted, bold: false, center: true);
			}
		}
	}

	private void FitLabel(Transform root, string text, float x, float y, float w, float h, float size, Color ink, bool bold = false, bool center = false)
	{
		TMP_Text tMP_Text = Label(root, text, x, y, w, h, size, ink, bold, center);
		tMP_Text.fontSizeMin = Math.Min(12f, size);
		tMP_Text.fontSizeMax = size;
		tMP_Text.enableAutoSizing = true;
	}

	private void Portrait(Transform root, CardFigure figure, float x, float y, float width, float height)
	{
		if (string.IsNullOrEmpty(figure.Id) || width < 4f || height < 4f)
		{
			return;
		}
		if (figure.Kind == "author")
		{
			GameObject gameObject = New("Contributor", root);
			float num = Math.Min(width, height);
			Place(gameObject, x + (width - num) * 0.5f, y, num, num);
			DrawAuthor(gameObject, figure.Id, num, num);
			return;
		}
		GameObject gameObject2 = New("Portrait frame", root);
		Place(gameObject2, x, y, width, height);
		gameObject2.AddComponent<RectMask2D>();
		GameObject gameObject3 = New("Game portrait", gameObject2.transform);
		Stretch(gameObject3.GetComponent<RectTransform>(), 0f);
		try
		{
			Image image = Paint(gameObject3, Color.white, raycast: false, round: false);
			image.preserveAspect = true;
			ImageLoader imageLoader = gameObject3.AddComponent<ImageLoader>();
			imageLoader._logo = image;
			ImageLoaderType type;
			switch (figure.Kind)
			{
			case "team":
				type = ImageLoaderType.TEAM;
				break;
			case "coach":
				type = ImageLoaderType.STAFF;
				break;
			case "tournament":
				type = ImageLoaderType.TOURNAMENT;
				break;
			case "player":
				type = ImageLoaderType.PLAYER;
				break;
			default:
				Discard(gameObject2);
				return;
			}
			imageLoader.Init(figure.Id, type, ignoreLoaded: true);
			RectTransform component = gameObject3.GetComponent<RectTransform>();
			component.localScale = Vector3.one;
			Stretch(component, 0f);
		}
		catch (System.Exception ex)
		{
			Discard(gameObject2);
			Plugin.Logger.LogWarning($"EM Community portrait {figure?.Kind}/{figure?.Id}: {ex.Message}");
		}
	}
}
