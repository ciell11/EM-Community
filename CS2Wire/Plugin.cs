using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace CS2Wire;

[BepInPlugin("local.cs2wire", "EM Community", "1.2.0")]
[BepInDependency("com.gri.emskin", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("local.iamgri.better", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
	internal const string Id = "local.cs2wire";

	internal const string Version = "1.2.0";

	internal const string DisplayName = "EM Community";

	internal static ManualLogSource Logger;

	internal static Harmony GameHarmony;

	internal static WireEngine Engine;

	internal static CoreBridge Core;

	internal static PressRoom Room;

	private static ConfigEntry<string> _language;

	private static ConfigEntry<bool> _historicalMarket;

	private static float _nextTick;

	private static readonly ConcurrentQueue<(int Epoch, string Slot, MatchReport Report)> Results = new ConcurrentQueue<(int, string, MatchReport)>();

	private static readonly ConcurrentQueue<(int Epoch, string Slot, string TournamentId, int Day, string Winner, string RunnerUp)> Titles = new ConcurrentQueue<(int, string, string, int, string, string)>();

	private static readonly ConcurrentQueue<(int Epoch, string Slot, StageResult Result)> StageResults = new ConcurrentQueue<(int, string, StageResult)>();

	private static readonly ConcurrentQueue<(int Epoch, string Slot, DealNote Deal)> Deals = new ConcurrentQueue<(int, string, DealNote)>();

	private static readonly ConcurrentQueue<(int Epoch, string Slot, DealNote Deal)> UserContracts = new ConcurrentQueue<(int, string, DealNote)>();

	private static readonly ConcurrentQueue<(int Epoch, RosterRelease Release)> Releases = new ConcurrentQueue<(int, RosterRelease)>();

	private static readonly ConcurrentQueue<(int Epoch, string Slot, string TournamentId, int Day)> Kickoffs = new ConcurrentQueue<(int, string, string, int)>();

	private static int _epoch;

	private static int _openedEpoch = -1;

	private static float _nextUpdate;

	private static float _nextWarning;

	private static float _nextOpenAttempt;

	private static float _snapshotAfter;

	private static string _openedSlot;

	private static bool _running;

	private static bool _tickLogged;

	internal static InboxWindow VanillaInbox;

	internal static bool HistoricalMarket => _historicalMarket?.Value ?? false;

	internal static bool Russian { get; private set; }

	internal static string L(string en, string ru)
	{
		return Russian ? ru : en;
	}

	public override void Load()
	{
		Logger = base.Log;
		_language = base.Config.Bind("Interface", "Language", "Auto", new ConfigDescription("Auto follows the selected game language.", new AcceptableValueList<string>("Auto", "EN", "RU")));
		_historicalMarket = base.Config.Bind("Career", "HistoricalFaZeMoves2026", defaultValue: true, "Use the native AI settlement to attempt the historical FaZe moves in careers starting on 1 January 2026.");
		base.Config.Remove(new ConfigDefinition("News", "WeeklyInboxDigest"));
		base.Config.Remove(new ConfigDefinition("Interface", "BreakingToasts"));
		base.Config.Remove(new ConfigDefinition("Interface", "SkipMatchResultPopup"));
		GameHarmony = new Harmony("local.cs2wire.game");
		Core = new CoreBridge();
		Engine = new WireEngine(new WireStore(Paths.ConfigPath));
		Room = new PressRoom();
		_running = Patch(GameHarmony, AccessTools.Method(typeof(EventSystem), "Update"), nameof(Tick));
		Patch(GameHarmony, AccessTools.PropertySetter(typeof(SlotController), "CurrentSlot"), nameof(SlotChanged));
		Patch(GameHarmony, AccessTools.Method(typeof(SlotController), "ResetGameData"), nameof(SlotChanged));
		Patch(GameHarmony, AccessTools.Method(typeof(InboxWindow), "Renew"), nameof(InboxRenewed));
		Patch(GameHarmony, AccessTools.Method(typeof(MatchesEngine), "RecordMatchResults"), nameof(MatchRecorded));
		Patch(GameHarmony, AccessTools.Method(typeof(MatchesEngine), "CloseWatchedMatch"), nameof(MatchRecorded));
		PatchRosterRelease();
		Patch(GameHarmony, AccessTools.Method(typeof(MemberContract), "NewContract"), nameof(OwnContractRegistered));
		Patch(GameHarmony, AccessTools.Method(typeof(AiDealSettlement), "ApplyAIDeal"), nameof(DealSettled));
		Patch(GameHarmony, AccessTools.Method(typeof(DataTournament), "Start"), nameof(TournamentStarted));
		Patch(GameHarmony, AccessTools.Method(typeof(DataTournament), "Finish"), nameof(TournamentFinished));
		Patch(GameHarmony, AccessTools.Method(typeof(Stage), "RecordMatch"), nameof(StageRecorded));
		if (_running)
		{
			Logger.LogMessage($"{DisplayName} {Version} loaded. Career mail and coverage.");
		}
	}

	internal static bool Patch(Harmony harmony, MethodBase original, string postfix)
	{
		try
		{
			if (original == null)
			{
				throw new MissingMethodException(postfix);
			}
			harmony.Patch(original, null, new HarmonyMethod(typeof(Plugin), postfix));
			return true;
		}
		catch (Exception ex)
		{
			Logger.LogError($"EM Community hook {original?.Name ?? postfix}: {ex}");
			return false;
		}
	}

	public override bool Unload()
	{
		_running = false;
		try
		{
			Engine?.FlushStoreOnly();
		}
		catch
		{
		}
		Room?.Dispose();
		GameHarmony?.UnpatchSelf();
		return true;
	}

	private static void SlotChanged()
	{
		Interlocked.Increment(ref _epoch);
	}

	private static void InboxRenewed(InboxWindow __instance)
	{
		VanillaInbox = __instance;
	}

	private static void MatchRecorded(DataMatch __0)
	{
		try
		{
			if (__0 == null || __0.ByTechicalIssue || !__0.IsMatchOver)
			{
				return;
			}
			string teamId = GlobalValues.TeamId;
			bool involvesClub = !string.IsNullOrEmpty(teamId) && (__0.Team1Id == teamId || __0.Team2Id == teamId);
			TypeMatch type = __0.Type;
			bool isFinal = (type & (TypeMatch.FINAL | TypeMatch.UB_GRAND_FINAL)) != 0;
			if (!involvesClub && !WireEngine.IsPlayoff(type) && !isFinal)
			{
				if (string.IsNullOrEmpty(__0.TournamentId))
				{
					return;
				}
				DataTournament dataTournament = ChunkedStorage<DataTournaments, DataTournament>.Get(__0.TournamentId);
				if (dataTournament == null || (dataTournament.Tier != TournamentType.T1 && dataTournament.Tier != TournamentType.Major))
				{
					return;
				}
			}
			int epoch = Volatile.Read(ref _epoch);
			string currentSlot = SlotController.CurrentSlot;
			int team1Score = __0.Team1Score;
			int team2Score = __0.Team2Score;
			if (!string.IsNullOrEmpty(currentSlot)
				&& !string.IsNullOrEmpty(__0.TournamentId)
				&& Math.Max(team1Score, team2Score) >= 1
				&& Math.Min(team1Score, team2Score) >= 0
				&& team1Score != team2Score)
			{
				string winnerId = __0.WinnerId;
				string loserId = __0.LosserId;
				SeriesSnapshot details = WireEngine.CaptureSeries(__0, winnerId, loserId);
				Results.Enqueue((epoch, currentSlot, new MatchReport(
					__0.Id,
					DayOf(GlobalValues.CurrentDate),
					__0.TournamentId,
					type,
					winnerId,
					loserId,
					Math.Max(team1Score, team2Score),
					Math.Min(team1Score, team2Score),
					details)));
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"EM Community match capture: {ex.Message}");
		}
	}

	private static void StageRecorded(Stage __instance, DataMatch __0)
	{
		try
		{
			if (__instance == null || __0 == null || __0.ByTechicalIssue || !__0.IsMatchOver || string.IsNullOrEmpty(__0.TournamentId))
			{
				return;
			}
			string slot = SlotController.CurrentSlot;
			if (string.IsNullOrEmpty(slot))
			{
				return;
			}
			DataTournament dataTournament = ChunkedStorage<DataTournaments, DataTournament>.Get(__0.TournamentId);
			if (dataTournament != null && dataTournament.Tier == TournamentType.T1)
			{
				MatchRecorded(__0);
			}
			else if (dataTournament != null && dataTournament.Tier == TournamentType.Major)
			{
				StageType stageType = __instance.StageType;
				if (stageType == StageType.Stage1 || stageType == StageType.Stage2 || stageType == StageType.Stage3)
				{
					string winnerId = __0.WinnerId;
					string loserId = __0.LosserId;
					int day = DayOf(GlobalValues.CurrentDate);
					int epoch = Volatile.Read(ref _epoch);
					Capture(winnerId, loserId, advanced: true, day, epoch);
					Capture(loserId, winnerId, advanced: false, day, epoch);
				}
			}

			void Capture(string id, string opponent, bool advanced, int day, int epoch)
			{
				if (!string.IsNullOrEmpty(id)
					&& !string.IsNullOrEmpty(opponent)
					&& __instance.TryGetParticipant(id, out TeamTournamentRecord participant)
					&& participant != null
					&& (advanced ? participant.IsAdvanced : participant.IsEliminated))
				{
					int total = participant.Wins + participant.Loses;
					if (total >= 3
						&& total <= 5
						&& (advanced ? participant.Wins : participant.Loses) == 3
						&& (__instance.StageType == StageType.Stage3 || id == GlobalValues.TeamId || (advanced ? participant.Loses : participant.Wins) <= 0))
					{
						StageResults.Enqueue((epoch, slot, new StageResult(
							__0.TournamentId,
							__instance.StageType,
							day,
							id,
							opponent,
							participant.Wins,
							participant.Loses,
							advanced,
							(__0.Team1Id == id) ? __0.Team1Score : __0.Team2Score,
							(__0.Team1Id == id) ? __0.Team2Score : __0.Team1Score)));
					}
				}
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"EM Community Swiss capture: {ex.Message}");
		}
	}

	private static void DealSettled(DataTeam __0, DataTeam __1, DataPlayer __2, int __3, bool __4)
	{
		try
		{
			string currentSlot = SlotController.CurrentSlot;
			if (!string.IsNullOrEmpty(currentSlot) && __0 != null && __2 != null && __2.TeamId == __0.Id)
			{
				Deals.Enqueue((Volatile.Read(ref _epoch), currentSlot, new DealNote(__2.Id, __1?.Id ?? "", __0.Id, __3, __4, DayOf(GlobalValues.CurrentDate))));
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"EM Community transfer capture: {ex.Message}");
		}
	}

	private static void PatchRosterRelease()
	{
		try
		{
			MethodInfo method = AccessTools.Method(typeof(ContractEngine), "EndContract", new Type[3]
			{
				typeof(DataUser),
				typeof(bool),
				typeof(DepartureReason)
			});
			if (method != null)
			{
				GameHarmony.Patch(method, new HarmonyMethod(typeof(Plugin), nameof(BeforeRosterRelease)), new HarmonyMethod(typeof(Plugin), nameof(AfterRosterRelease)));
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"{DisplayName} roster observation: {ex.Message}");
		}
	}

	private static void BeforeRosterRelease(DataUser __0, out RosterRelease __state)
	{
		__state = null;
		try
		{
			string teamId = GlobalValues.TeamId;
			string currentSlot = SlotController.CurrentSlot;
			if (__0 == null || __0.TryCast<DataPlayer>() == null || string.IsNullOrEmpty(teamId) || string.IsNullOrEmpty(currentSlot) || __0.TeamId != teamId)
			{
				return;
			}
			Il2CppSystem.Collections.Generic.List<string> list = GlobalValues.DataTeam?.MainSquad;
			if (list != null && list.Count >= 4)
			{
				string[] array = new string[Math.Min(list.Count, 5)];
				for (int i = 0; i < array.Length; i++)
				{
					array[i] = list[i];
				}
				__state = new RosterRelease(currentSlot, DayOf(GlobalValues.CurrentDate), teamId, array);
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"{DisplayName} roster capture: {ex.Message}");
		}
	}

	private static void AfterRosterRelease(RosterRelease __state)
	{
		if (__state != null)
		{
			Releases.Enqueue((Volatile.Read(ref _epoch), __state));
		}
	}

	private static void OwnContractRegistered(ContractOffer __0)
	{
		try
		{
			string currentSlot = SlotController.CurrentSlot;
			string teamId = GlobalValues.TeamId;
			if (!string.IsNullOrEmpty(currentSlot)
				&& !string.IsNullOrEmpty(teamId)
				&& __0 != null
				&& !__0.IsStaffDeal
				&& !__0.IsRetirementReservation
				&& (__0.TeamInput == teamId || __0.TeamOutput == teamId)
				&& !string.IsNullOrEmpty(__0.UserId)
				&& !string.IsNullOrEmpty(__0.TeamInput))
			{
				int today = DayOf(GlobalValues.CurrentDate);
				int effectiveDay = (__0.TransferDate.Ticks > 0) ? DayOf(__0.TransferDate) : today;
				UserContracts.Enqueue((Volatile.Read(ref _epoch), currentSlot, new DealNote(
					__0.UserId,
					__0.TeamOutput ?? "",
					__0.TeamInput,
					__0.TransferPrice,
					__0.TypeContract == TypeContract.LOAN,
					today,
					effectiveDay)));
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"{DisplayName} contract observation: {ex.Message}");
		}
	}

	private static void TournamentStarted(DataTournament __instance)
	{
		try
		{
			string currentSlot = SlotController.CurrentSlot;
			if (!string.IsNullOrEmpty(currentSlot) && __instance != null && __instance.Tier == TournamentType.T1 && !string.IsNullOrEmpty(__instance.Id))
			{
				Kickoffs.Enqueue((Volatile.Read(ref _epoch), currentSlot, __instance.Id, DayOf(GlobalValues.CurrentDate)));
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"{DisplayName} tournament start observation: {ex.Message}");
		}
	}

	private static void TournamentFinished(DataTournament __instance)
	{
		try
		{
			string currentSlot = SlotController.CurrentSlot;
			if (string.IsNullOrEmpty(currentSlot) || __instance == null)
			{
				return;
			}
			Il2CppSystem.Collections.Generic.List<TournamentFinalData> finalList = __instance.FinalList;
			if (finalList == null || finalList.Count < 2)
			{
				return;
			}
			string winner = null;
			string runnerUp = null;
			for (int i = 0; i < finalList.Count; i++)
			{
				if (winner != null && runnerUp != null)
				{
					break;
				}
				TournamentFinalData entry = finalList[i];
				if (entry == null)
				{
					continue;
				}
				if (entry.Place == 1)
				{
					winner = entry.TeamId;
				}
				else if (entry.Place == 2)
				{
					runnerUp = entry.TeamId;
				}
			}
			if (!string.IsNullOrEmpty(winner) && !string.IsNullOrEmpty(runnerUp) && winner != runnerUp)
			{
				Titles.Enqueue((Volatile.Read(ref _epoch), currentSlot, __instance.Id, DayOf(GlobalValues.CurrentDate), winner, runnerUp));
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning($"EM Community final capture: {ex.Message}");
		}
	}

	internal static int DayOf(Il2CppSystem.DateTime date)
	{
		return (int)(date.Ticks / 864000000000L);
	}

	private static void Tick()
	{
		if (!_running)
		{
			return;
		}
		float unscaledTime = Time.unscaledTime;
		if (unscaledTime < _nextTick)
		{
			return;
		}
		_nextTick = unscaledTime + 0.15f;
		try
		{
			if (!_tickLogged)
			{
				_tickLogged = true;
				Logger.LogMessage("EM Community EventSystem tick active.");
			}
			Core.Poll(unscaledTime);
			SceneController instance = SceneController.Instance;
			string currentSlot = SlotController.CurrentSlot;
			if (instance == null || instance.CurrentState != GameState.Managing || GlobalValues.WatchingMatch || string.IsNullOrEmpty(currentSlot) || GlobalValues.IsTutorial || GlobalValues.DataTeam == null)
			{
				Room.Suspend();
				if (instance != null)
				{
					GameState currentState = instance.CurrentState;
					if (currentState == GameState.MainMenu || currentState == GameState.Intro)
					{
						if (_openedSlot != null)
						{
							Engine.FlushStoreOnly();
							_openedSlot = null;
						}
						Results.Clear();
						Titles.Clear();
						StageResults.Clear();
						Deals.Clear();
						UserContracts.Clear();
						Releases.Clear();
						Kickoffs.Clear();
					}
				}
				return;
			}
			int currentEpoch = Volatile.Read(ref _epoch);
			if (_openedEpoch != currentEpoch || _openedSlot != currentSlot)
			{
				if (unscaledTime < _nextOpenAttempt)
				{
					return;
				}
				Room.Reset();
				if (!Engine.Open(currentSlot))
				{
					_nextOpenAttempt = unscaledTime + 5f;
					return;
				}
				_openedSlot = currentSlot;
				_openedEpoch = currentEpoch;
				_nextOpenAttempt = 0f;
				_snapshotAfter = unscaledTime + 5f;
				_nextUpdate = 0f;
				Logger.LogInfo("EM Community career archive opened.");
			}
			if (unscaledTime >= _nextUpdate)
			{
				_nextUpdate = unscaledTime + 1f;
				if (_language.Value == "RU")
				{
					Russian = true;
				}
				else if (_language.Value == "Auto")
				{
					LanguageSettings langSettings = LanguageSettings.Instance;
					if (langSettings != null && langSettings.IsInitialized)
					{
						UnityEngine.Localization.Locale selectedLocale = LocalizationSettings.SelectedLocale;
						Russian = selectedLocale != null && (selectedLocale.Identifier.Code?.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ?? false);
					}
					else
					{
						Russian = false;
					}
				}
				else
				{
					Russian = false;
				}
				int today = DayOf(GlobalValues.CurrentDate);
				int prevDay = Engine.State.Day;
				Stopwatch sw = Stopwatch.StartNew();
				Engine.SetDate(today);
				if (unscaledTime >= _snapshotAfter)
				{
					Engine.AdvanceSpotlightIndex();
				}
				while (Deals.TryDequeue(out var dealItem))
				{
					if (dealItem.Epoch == _openedEpoch && dealItem.Slot == currentSlot && dealItem.Deal.Day <= today)
					{
						Engine.RecordDeal(dealItem.Deal);
					}
				}
				while (UserContracts.TryDequeue(out var contractItem))
				{
					if (contractItem.Epoch == _openedEpoch && contractItem.Slot == currentSlot && contractItem.Deal.Day <= today)
					{
						Engine.ObserveUserContract(contractItem.Deal);
					}
				}
				Engine.PublishClubActions();
				while (Releases.TryDequeue(out var releaseItem))
				{
					if (releaseItem.Epoch == _openedEpoch && releaseItem.Release.Slot == currentSlot && releaseItem.Release.Day <= today)
					{
						Engine.ObserveClubReleases(releaseItem.Release);
					}
				}
				while (Kickoffs.TryDequeue(out var kickoffItem))
				{
					if (kickoffItem.Epoch == _openedEpoch && kickoffItem.Slot == currentSlot && kickoffItem.Day <= today)
					{
						Engine.CoverTierOneOpening(kickoffItem.TournamentId, kickoffItem.Day);
					}
				}
				while (Titles.TryDequeue(out var titleItem))
				{
					if (titleItem.Epoch == _openedEpoch && titleItem.Slot == currentSlot)
					{
						Engine.Title(titleItem.TournamentId, titleItem.Day, titleItem.Winner, titleItem.RunnerUp);
					}
				}
				while (StageResults.TryDequeue(out var stageItem))
				{
					if (stageItem.Epoch == _openedEpoch && stageItem.Slot == currentSlot)
					{
						Engine.SwissResult(stageItem.Result);
					}
				}
				while (Results.TryDequeue(out var matchItem))
				{
					if (matchItem.Epoch == _openedEpoch && matchItem.Slot == currentSlot)
					{
						Engine.Match(matchItem.Report);
					}
				}
				if (unscaledTime >= _snapshotAfter)
				{
					Engine.Snapshot(today);
				}
				Engine.Flush();
				if (Engine.State.Day != prevDay)
				{
					Logger.LogInfo($"EM Community issue {today}: {sw.ElapsedMilliseconds} ms, {Engine.PublishedOn(today)} items.");
				}
				Room.Refresh();
			}
			Room.Attach();
		}
		catch (Exception ex)
		{
			if (unscaledTime >= _nextWarning)
			{
				_nextWarning = unscaledTime + 10f;
				Logger.LogError($"EM Community frame: {ex}");
			}
		}
	}
}
