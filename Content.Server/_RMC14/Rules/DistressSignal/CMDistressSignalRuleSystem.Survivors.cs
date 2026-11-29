using System.Linq;
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.Coordinates;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Rules.DistressSignal;

public sealed partial class CMDistressSignalRuleSystem
{
    /// <summary>
    /// Main survivor spawning handler. Delegates to helper methods for job collection,
    /// candidate assignment, and individual survivor spawning.
    /// </summary>
    /// <param name="comp">The distress signal rule component.</param>
    /// <param name="ev">The rule player spawning event.</param>
    /// <param name="initialPlayerCount">Player count before any players were removed from the pool (for correct totalSurvivors calculation).</param>
    private void SpawnSurvivors(CMDistressSignalRuleComponent comp, RulePlayerSpawningEvent ev, int initialPlayerCount)
    {
        if (!comp.SpawnSurvivors || comp.SurvivorJobs.Count == 0)
            return;

        if (ActiveNightmareScenario == null)
        {
            var compCopy = comp;
            IEnumerable<(ProtoId<JobPrototype> Job, int Amount)> jobs = comp.SurvivorJobs
                .Where(entry => entry.Job != compCopy.CivilianSurvivorJob)
                .OrderBy(_ => _random.Next());

            if (comp.SurvivorJobs.TryFirstOrNull(entry => entry.Job == compCopy.CivilianSurvivorJob, out var civJob))
                jobs = jobs.Append(civJob.Value);

            comp.SurvivorJobs = jobs.ToList();
        }

        var possibleJobs = CollectPossibleSurvivorJobs(comp);
        var (spawners, spawnersLeft) = FindSurvivorSpawners(possibleJobs);
        var candidates = CollectSurvivorCandidates(comp, ev);

        SpawnSurvivorsFromCandidates(comp, ev, candidates, spawners, spawnersLeft, initialPlayerCount);
    }

    private List<ProtoId<JobPrototype>> CollectPossibleSurvivorJobs(CMDistressSignalRuleComponent comp)
    {
        var jobs = new List<ProtoId<JobPrototype>>();
        jobs.AddRange(comp.SurvivorJobs.Select(x => x.Job));
        if (comp.SurvivorJobOverrides != null)
            jobs.AddRange(comp.SurvivorJobOverrides.Values);
        if (comp.SurvivorJobVariants != null)
            jobs.AddRange(comp.SurvivorJobVariants.Values.SelectMany(x => x).Select(x => x.Variant));
        if (comp.SurvivorJobVariantScenarios != null)
            jobs.AddRange(comp.SurvivorJobVariantScenarios.Values.SelectMany(x => x).Select(x => x.Special));
        return jobs;
    }

    private (Dictionary<ProtoId<JobPrototype>, List<EntityUid>> Spawners,
             Dictionary<ProtoId<JobPrototype>, List<EntityUid>> SpawnersLeft)
        FindSurvivorSpawners(List<ProtoId<JobPrototype>> possibleJobs)
    {
        var spawners = new Dictionary<ProtoId<JobPrototype>, List<EntityUid>>();
        var spawnerQuery = EntityQueryEnumerator<SpawnPointComponent>();
        while (spawnerQuery.MoveNext(out var spawnId, out var spawnComp))
        {
            if (spawnComp.Job is { } job && possibleJobs.Contains(job))
                spawners.GetOrNew(job).Add(spawnId);
        }

        var spawnersLeft = spawners.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToList());
        return (spawners, spawnersLeft);
    }

    private Dictionary<ProtoId<JobPrototype>, List<NetUserId>[]> CollectSurvivorCandidates(
        CMDistressSignalRuleComponent comp,
        RulePlayerSpawningEvent ev)
    {
        var priorities = Enum.GetValues<JobPriority>().Length;
        var candidates = new Dictionary<ProtoId<JobPrototype>, List<NetUserId>[]>();

        foreach (var job in comp.SurvivorJobs)
        {
            var jobList = new List<NetUserId>[priorities];
            for (var i = 0; i < jobList.Length; i++)
            {
                jobList[i] = [];
            }
            candidates[job.Job] = jobList;
        }

        foreach (var player in ev.PlayerPool)
        {
            foreach (var (job, players) in candidates)
            {
                TryAddSurvivorCandidate(player.UserId, job, players, comp);
            }
        }

        return candidates;
    }

    private void TryAddSurvivorCandidate(
        NetUserId id,
        ProtoId<JobPrototype> job,
        List<NetUserId>[] players,
        CMDistressSignalRuleComponent comp)
    {
        if (!IsJobAllowed(id, comp.CivilianSurvivorJob) || !IsJobAllowed(id, job))
            return;

        var sources = GetSurvivorSources(id, job, comp);
        if (sources.Count > 0)
            players[(int)sources[0].Priority].Add(id);
    }

    private List<(ProtoId<JobPrototype> Job, JobPriority Priority)> GetSurvivorSources(
        NetUserId id,
        ProtoId<JobPrototype> job,
        CMDistressSignalRuleComponent comp)
    {
        var sources = new List<(ProtoId<JobPrototype> Job, JobPriority Priority)>();
        if (!_prefsManager.TryGetCachedPreferences(id, out var preferences))
            return sources;

        TryAddSource(job);

        if (comp.SurvivorJobOverrides != null)
        {
            foreach (var (originalJob, overrideJob) in comp.SurvivorJobOverrides)
            {
                if (overrideJob == job && originalJob != job)
                    TryAddSource(originalJob);
            }
        }

        return sources.OrderByDescending(source => source.Priority).ToList();

        void TryAddSource(ProtoId<JobPrototype> source)
        {
            if (preferences.JobPriorities.TryGetValue(source, out var priority) &&
                priority > JobPriority.Never &&
                HasSurvivorCharacter(id, job, source, comp))
            {
                sources.Add((source, priority));
            }
        }
    }

    private bool HasSurvivorCharacter(
        NetUserId id,
        ProtoId<JobPrototype> job,
        ProtoId<JobPrototype> source,
        CMDistressSignalRuleComponent comp)
    {
        foreach (var rosterJob in GetSurvivorRosterJobs(job, source, comp))
        {
            if (_rmcCharacters.HasCharacterForJob(id, rosterJob, profile => IsSurvivorOptedIn(profile, source)))
                return true;
        }

        return false;
    }

    private HashSet<ProtoId<JobPrototype>> GetSurvivorRosterJobs(
        ProtoId<JobPrototype> job,
        ProtoId<JobPrototype> source,
        CMDistressSignalRuleComponent comp)
    {
        var jobs = new HashSet<ProtoId<JobPrototype>>();
        AddJob(job);
        AddJob(source);
        return jobs;

        void AddJob(ProtoId<JobPrototype> add)
        {
            jobs.Add(add);

            if (comp.SurvivorJobVariants != null && comp.SurvivorJobVariants.TryGetValue(add, out var variants))
                jobs.UnionWith(variants.Select(x => x.Variant));

            if (comp.SurvivorJobVariantScenarios != null &&
                comp.SurvivorJobVariantScenarios.TryGetValue(add, out var scenarioVariants))
            {
                jobs.UnionWith(scenarioVariants.Select(x => x.Special));
            }
        }
    }

    private bool IsSurvivorOptedIn(HumanoidCharacterProfile profile, ProtoId<JobPrototype> source)
    {
        var scenario = ActiveNightmareScenario;
        if (!RMCNightmareScenario.IsRegular(scenario))
            return !profile.DisabledSurvivorInserts.Contains(scenario!);

        if (SelectedPlanetMapId is not { } mapId)
            return true;

        var key = HumanoidCharacterProfile.GetSurvivorBaseScenarioKey(mapId.Id, source.Id);
        return !profile.DisabledSurvivorInserts.Contains(key);
    }

    private Predicate<HumanoidCharacterProfile> GetSurvivorFilter(
        ProtoId<JobPrototype> job,
        List<(ProtoId<JobPrototype> Job, JobPriority Priority)> sources,
        CMDistressSignalRuleComponent comp)
    {
        var rosters = sources.Select(x => (x.Job, Roster: GetSurvivorRosterJobs(job, x.Job, comp))).ToList();
        return profile => rosters.Any(x =>
            IsSurvivorOptedIn(profile, x.Job) && x.Roster.Overlaps(profile.JobPreferences));
    }

    private void SpawnSurvivorsFromCandidates(
        CMDistressSignalRuleComponent comp,
        RulePlayerSpawningEvent ev,
        Dictionary<ProtoId<JobPrototype>, List<NetUserId>[]> candidates,
        Dictionary<ProtoId<JobPrototype>, List<EntityUid>> spawners,
        Dictionary<ProtoId<JobPrototype>, List<EntityUid>> spawnersLeft,
        int initialPlayerCount)
    {
        var priorities = Enum.GetValues<JobPriority>().Length;
        var totalSurvivors = (int)Math.Clamp((int)Math.Round(initialPlayerCount / _marinesPerSurvivor), _minimumSurvivors, _maximumSurvivors);
        var selected = 0;

        for (var i = priorities - 1; i >= 0; i--)
        {
            foreach (var (job, players) in candidates)
            {
                var ignoreLimit = comp.IgnoreMaximumSurvivorJobs.Contains(job);
                var playerNames = players[i].Select(p => ev.Profiles.TryGetValue(p, out var prof) ? prof.Name : p.ToString());
                Log.Info($"Rolling survivor job {job} with priority {i} and players {string.Join(", ", playerNames)}");
                while (players[i].Count > 0 && (ignoreLimit || selected < totalSurvivors))
                {
                    if (TrySpawnSingleSurvivor(job, players[i], comp, ev, spawnersLeft, spawners, out var playerId))
                    {
                        var name = ev.Profiles.TryGetValue(playerId, out var prof) ? prof.Name : playerId.ToString();
                        Log.Info($"Spawned survivor job {job} with name/id {name}, ignore limit: {ignoreLimit}");
                        RemoveCandidateFromAllLists(candidates, playerId);
                        if (!ignoreLimit)
                            selected++;
                    }
                    else
                    {
                        Log.Info($"Stopped rolling survivor job {job}");
                        break;
                    }
                }
            }
        }
    }

    private void RemoveCandidateFromAllLists(
        Dictionary<ProtoId<JobPrototype>, List<NetUserId>[]> candidates,
        NetUserId playerId)
    {
        foreach (var (_, priorityLists) in candidates)
        {
            foreach (var list in priorityLists)
            {
                list.Remove(playerId);
            }
        }
    }

    private bool TrySpawnSingleSurvivor(
        ProtoId<JobPrototype> job,
        List<NetUserId> list,
        CMDistressSignalRuleComponent comp,
        RulePlayerSpawningEvent ev,
        Dictionary<ProtoId<JobPrototype>, List<EntityUid>> spawnersLeft,
        Dictionary<ProtoId<JobPrototype>, List<EntityUid>> spawners,
        out NetUserId spawnedId)
    {
        var playerId = _random.Pick(list);
        if (!_player.TryGetSessionById(playerId, out var player))
        {
            list.Remove(playerId);
            spawnedId = default;
            return false;
        }

        var sources = GetSurvivorSources(playerId, job, comp);
        var filter = GetSurvivorFilter(job, sources, comp);
        var spawnAsJob = DetermineSurvivorJob(
            job,
            playerId,
            comp,
            filter,
            out var scenarioSuccess,
            out var prioritized,
            out var stop);
        if (stop)
        {
            spawnedId = default;
            return false;
        }

        var selectRandomVariant = !scenarioSuccess &&
                                  !prioritized &&
                                  (SelectedPlanetMap?.Comp.SelectRandomSurvivorVariant ?? false);
        if (!DecrementOriginalJobSlot(job, comp, selectRandomVariant, ref spawnAsJob))
        {
            spawnedId = default;
            return false;
        }

        var spawner = FindSurvivorSpawner(spawnAsJob, comp, spawnersLeft, spawners, out stop);
        if (stop)
        {
            spawnedId = default;
            return false;
        }

        list.Remove(playerId);
        ev.PlayerPool.Remove(player);
        GameTicker.PlayerJoinGame(player);

        var profileJobs = sources.Select(source => source.Job).Prepend(job).Prepend(spawnAsJob);
        var profile = SelectSpawnProfile(player, profileJobs, filter);
        var coordinates = _transform.GetMoverCoordinates(spawner);
        var survivorMob = _stationSpawning.SpawnPlayerMob(coordinates, spawnAsJob, profile, null);

        if (!_mind.TryGetMind(playerId, out var mind))
            mind = _mind.CreateMind(playerId);

        RemCompDeferred<TacticalMapUserComponent>(survivorMob);
        _mind.TransferTo(mind.Value, survivorMob);
        _roles.MindAddJobRole(mind.Value, jobPrototype: spawnAsJob);
        _playTime.PlayerRolesChanged(player);

        RaiseLocalEvent(survivorMob, new PlayerSpawnCompleteEvent(survivorMob, player, spawnAsJob, false, true, 0, default, profile), true);

        spawnedId = playerId;
        return true;
    }

    private ProtoId<JobPrototype> DetermineSurvivorJob(
        ProtoId<JobPrototype> job,
        NetUserId playerId,
        CMDistressSignalRuleComponent comp,
        Predicate<HumanoidCharacterProfile> filter,
        out bool scenarioSuccess,
        out bool prioritized,
        out bool stop)
    {
        stop = false;
        prioritized = false;
        var spawnAsJob = job;

        scenarioSuccess = TryGetScenarioJob(job, playerId, comp, filter, ref spawnAsJob, ref stop);
        if (stop)
            return spawnAsJob;

        if (!scenarioSuccess)
        {
            prioritized = CheckVariantJob(job, playerId, comp, filter, ref spawnAsJob, ref stop);
        }

        return spawnAsJob;
    }

    private bool TryGetScenarioJob(
        ProtoId<JobPrototype> job,
        NetUserId playerId,
        CMDistressSignalRuleComponent comp,
        Predicate<HumanoidCharacterProfile> filter,
        ref ProtoId<JobPrototype> spawnAsJob,
        ref bool stop)
    {
        if (comp.SurvivorJobVariantScenarios == null ||
            !comp.SurvivorJobVariantScenarios.TryGetValue(job, out var scenarioJobsList))
        {
            return false;
        }

        if (TryGetPreferredSurvivorJobIndex(playerId, job, scenarioJobsList, filter, out var preferredIndex) &&
            TryUseSurvivorJobAtIndex(playerId, scenarioJobsList, preferredIndex, ref spawnAsJob))
        {
            return true;
        }

        for (var i = 0; i < scenarioJobsList.Count; i++)
        {
            if (TryUseSurvivorJobAtIndex(playerId, scenarioJobsList, i, ref spawnAsJob))
                return true;
        }

        stop = true;
        return true;
    }

    /// <summary>
    /// Checks if a variant job can be assigned, using one that the player has a character for if possible.
    /// Otherwise, matches legacy: iterates in order, picks first allowed.
    /// Does NOT use random selection — selectRandomVariant only affects DecrementOriginalJobSlot.
    /// </summary>
    /// <returns>True if the variant that was picked is one that the player prioritized, which should not be randomized.</returns>
    private bool CheckVariantJob(
        ProtoId<JobPrototype> job,
        NetUserId playerId,
        CMDistressSignalRuleComponent comp,
        Predicate<HumanoidCharacterProfile> filter,
        ref ProtoId<JobPrototype> spawnAsJob,
        ref bool stop)
    {
        if (comp.SurvivorJobVariants == null ||
            !comp.SurvivorJobVariants.TryGetValue(job, out var variants))
        {
            return false;
        }

        if (TryGetPreferredSurvivorJobIndex(playerId, job, variants, filter, out var preferredIndex) &&
            TryUseSurvivorJobAtIndex(playerId, variants, preferredIndex, ref spawnAsJob))
        {
            return spawnAsJob != job;
        }

        for (var i = 0; i < variants.Count; i++)
        {
            if (TryUseSurvivorJobAtIndex(playerId, variants, i, ref spawnAsJob))
                return false;
        }

        stop = true;
        return false;
    }

    private bool TryGetPreferredSurvivorJobIndex(
        NetUserId playerId,
        ProtoId<JobPrototype> baseJob,
        List<(ProtoId<JobPrototype> Job, int Amount)> jobs,
        Predicate<HumanoidCharacterProfile> filter,
        out int selectedIndex)
    {
        selectedIndex = -1;
        var prioritized = new List<int>();

        for (var i = 0; i < jobs.Count; i++)
        {
            var (job, amount) = jobs[i];
            if (amount != -1 && amount <= 0)
                continue;

            if (!IsJobAllowed(playerId, job))
                continue;

            if (!_rmcCharacters.HasCharacterForJob(playerId, job, filter))
                continue;

            if (job != baseJob)
                prioritized.Add(i);
            else if (selectedIndex == -1)
                selectedIndex = i;
        }

        if (prioritized.Count > 0)
            selectedIndex = _random.Pick(prioritized);

        return selectedIndex != -1;
    }

    private bool TryUseSurvivorJobAtIndex(
        NetUserId playerId,
        List<(ProtoId<JobPrototype> Job, int Amount)> jobs,
        int index,
        ref ProtoId<JobPrototype> spawnAsJob)
    {
        var (job, amount) = jobs[index];
        if (!IsJobAllowed(playerId, job))
            return false;

        if (amount == -1)
        {
            spawnAsJob = job;
            return true;
        }

        if (amount <= 0)
            return false;

        jobs[index] = (job, amount - 1);
        spawnAsJob = job;
        return true;
    }

    /// <summary>
    /// Decrements the original job's slot count. Also, handles random variant override when enabled.
    /// This matches legacy behavior where the decrement always targets the original job, not the variant.
    /// </summary>
    private bool DecrementOriginalJobSlot(
        ProtoId<JobPrototype> job,
        CMDistressSignalRuleComponent comp,
        bool selectRandomVariant,
        ref ProtoId<JobPrototype> spawnAsJob)
    {
        for (var i = 0; i < comp.SurvivorJobs.Count; i++)
        {
            var (survJob, amount) = comp.SurvivorJobs[i];
            if (survJob != job)
                continue;

            if (selectRandomVariant &&
                comp.SurvivorJobVariants != null &&
                comp.SurvivorJobVariants.TryGetValue(job, out var randomInsertList) &&
                randomInsertList.Count > 0)
            {
                spawnAsJob = _random.Pick(randomInsertList).Variant;
            }

            if (amount == -1)
                return true;

            if (amount <= 0)
                return false;

            comp.SurvivorJobs[i] = (survJob, amount - 1);
        }
        return true;
    }

    private EntityUid FindSurvivorSpawner(
        ProtoId<JobPrototype> spawnAsJob,
        CMDistressSignalRuleComponent comp,
        Dictionary<ProtoId<JobPrototype>, List<EntityUid>> spawnersLeft,
        Dictionary<ProtoId<JobPrototype>, List<EntityUid>> spawners,
        out bool stop)
    {
        stop = false;

        if (!spawnersLeft.TryGetValue(spawnAsJob, out var jobSpawners) &&
            !spawnersLeft.TryGetValue(comp.CivilianSurvivorJob, out jobSpawners))
        {
            stop = true;
            return default;
        }

        if (jobSpawners.Count == 0)
        {
            if (spawners.TryGetValue(comp.CivilianSurvivorJob, out var fallbackSpawners))
            {
                jobSpawners.Clear();
                jobSpawners.AddRange(fallbackSpawners);
            }

            if (jobSpawners.Count == 0)
            {
                stop = true;
                return default;
            }
        }

        return _random.PickAndTake(jobSpawners);
    }
}
