using System;
using System.Collections;
using System.Linq;
using Firebase.Extensions;
using Firebase.Firestore;
using UnityEngine;

/// <summary>
/// The launch the app is running for Plataforma (Uniandes), if any, and how its participant becomes a MiniSEL profile.
/// Plataforma is the source of truth for the profiles it launches: whatever it sends overwrites ours.
/// </summary>
public static class PlataformaSession
{
    /// <summary>The redeemed launch in progress (null when the app was opened normally).</summary>
    public static PlataformaClient.Launch CurrentLaunch { get; private set; }
    public static bool IsActive => CurrentLaunch != null;

    public static void Begin(PlataformaClient.Launch launch) => CurrentLaunch = launch;
    public static void End() => CurrentLaunch = null;

    /// <summary>
    /// The launch starts: its profile is kept on this tablet (it survives the profile list being reloaded) and, like its
    /// sessions, isn't uploaded until Plataforma is told the launch was completed.
    /// </summary>
    public static void BeginAndHold(PlataformaClient.Launch launch, UserData profile, bool profileOnServer)
    {
        Begin(launch);
        PlataformaLaunchStore.Hold(launch, profile.id_jugador, profileOnServer);
        DatabaseManager.AddPendingUserData(profile);
    }

    /// <summary>
    /// Deletes everything a held launch left on this tablet (its sessions, and its profile if it never reached Firestore)
    /// and stops holding it. A profile that is in Firestore keeps its server copy, which comes back on the next reload.
    /// </summary>
    public static void DiscardHeld(HeldLaunch held)
    {
        if (held == null) return;
        var removed = 0;
        foreach (var sessionId in held.sessionIds)
        {
            removed += DatabaseManager.RemoveSessionDocs(DatabaseManager.pendingSessionsToUpload, sessionId);
            removed += DatabaseManager.RemoveSessionDocs(UserDataManager.userAnayticsPerGame, sessionId);
        }
        PlataformaLaunchStore.Release(held.LaunchId);
        //The same child may have been launched again: that launch still needs the profile
        if (!PlataformaLaunchStore.IsHeldProfile(held.profileId))
        {
            DatabaseManager.pendingUserDatasToUpload.RemoveAll(x => x.id_jugador == held.profileId);
            if (!held.profileOnServer)
            {
                DatabaseManager.userDatas.RemoveAll(x => x.id_jugador == held.profileId);
                DatabaseManager.ForgetLocalOnlyProfile(held.profileId);
            }
        }
        if (IsActive && CurrentLaunch.launch_id == held.LaunchId) End();
        DatabaseManager.SaveLocalCopy();
        Debug.Log($"Plataforma: launch {held.LaunchId} discarded, {removed} documents removed");
    }

    /// <summary>
    /// Adds the launch id to a session's "prueba" document when the session belongs to the launch in progress: same
    /// project and pin as the launched participant. Sessions not launched from Plataforma don't get the field at all.
    /// </summary>
    public static void AddLaunchIdTo(System.Collections.Generic.Dictionary<string, object> testDoc, UserData player)
    {
        if (!BelongsToCurrentLaunch(player)) return;
        testDoc[DataIds.launchId] = CurrentLaunch.launch_id;
    }

    public enum CompleteOutcome
    {
        Completed, //Plataforma recorded it: the launch's data can be uploaded
        Rejected,  //Plataforma won't take it (expired, unknown or not matching): its data is deleted from the tablet
        Retry,     //couldn't be told now (no internet, Plataforma down, a problem of ours): everything stays held
    }

    /// <summary>What to do with a held launch after the /complete answer. Pure, so it can be tested.</summary>
    public static CompleteOutcome OutcomeFor(PlataformaClient.Status status)
    {
        switch (status)
        {
            case PlataformaClient.Status.Ok: return CompleteOutcome.Completed;
            case PlataformaClient.Status.UnknownLaunch:  //404: Plataforma answers this for an expired launch
            case PlataformaClient.Status.LaunchMismatch:
            case PlataformaClient.Status.BadSeal:
                return CompleteOutcome.Rejected;
            default: return CompleteOutcome.Retry; //bad_request too: a bug of ours must not delete the children's data
        }
    }

    /// <summary>
    /// The finished_at sent to Plataforma: now when the applicator closes the launch right after it ends, the time its
    /// last session finished when it is completed later (the app was closed before).
    /// </summary>
    public static DateTime FinishedAtFor(HeldLaunch held, bool closingNow, DateTime nowUtc)
    {
        if (closingNow) return nowUtc;
        if (DateTime.TryParse(held?.lastFinishedAtUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var at))
            return DateTime.SpecifyKind(at, DateTimeKind.Utc);
        return nowUtc;
    }

    public enum HeldAction
    {
        Wait,     //the launch in progress: Historias waits for the applicator's choice, Juegos for its session to finish
        Complete, //it has finished sessions: Plataforma is told, then it is uploaded
        Discard,  //left (app closed, new link) without any finished session: nothing to report, its leftovers are deleted
    }

    /// <summary>What the start screen does with a held launch. Pure, so it can be tested.</summary>
    public static HeldAction ActionFor(HeldLaunch held, bool isTheLaunchInProgress, bool narrativeApp)
    {
        if (isTheLaunchInProgress)
            return !narrativeApp && held.HasFinishedSessions ? HeldAction.Complete : HeldAction.Wait;
        return held.HasFinishedSessions ? HeldAction.Complete : HeldAction.Discard;
    }

    /// <summary>
    /// Plataforma recorded the launch: it stops being held, so its sessions and profile upload normally. A session it
    /// left unfinished (the app was closed mid-story) is deleted first, it was never reported.
    /// </summary>
    public static void ReleaseCompleted(HeldLaunch held)
    {
        foreach (var sessionId in held.sessionIds)
        {
            if (held.finishedSessionIds.Contains(sessionId)) continue;
            DatabaseManager.RemoveSessionDocs(DatabaseManager.pendingSessionsToUpload, sessionId);
            DatabaseManager.RemoveSessionDocs(UserDataManager.userAnayticsPerGame, sessionId);
        }
        PlataformaLaunchStore.Release(held.LaunchId);
        if (IsActive && CurrentLaunch.launch_id == held.LaunchId) End();
        //Its profile is uploaded together with its sessions, like any profile with a finished session
        DatabaseManager.ForgetLocalOnlyProfile(held.profileId);
    }

    public static bool BelongsToCurrentLaunch(UserData player) =>
        IsActive && player != null
        && player.id_proyecto == CurrentLaunch.id_proyecto
        && player.pin == CurrentLaunch.participant?.pin;

    /// <summary>
    /// The profile fields Plataforma sends, as a fresh normalized profile. Codes missing in the answer are taken from the
    /// text (the profile resolves text first, then code); anything missing altogether is unknown (99).
    /// </summary>
    public static UserData FromParticipant(string idProyecto, PlataformaClient.Participant p)
    {
        var profile = new UserData
        {
            pin = p.pin,
            id_proyecto = idProyecto,
            edad = p.edad ?? FirebaseAnonymousLoginUI.UnknownNumber,
            grado = p.grado ?? FirebaseAnonymousLoginUI.UnknownNumber,
            genero = p.genero,
            gen_cod = p.gen_cod ?? UserData.UnknownGenderCode,
            nivel = p.nivel,
            nivel_cod = p.nivel_cod ?? UserData.UnknownLevelCode,
            sector = p.sector,
            sector_cod = p.sector_cod ?? UserData.UnknownSectorCode,
            lugar_nacimiento = FirebaseAnonymousLoginUI.CleanBirthplace(p.lugar_nacimiento),
        };
        profile.NormalizeFields();
        return profile;
    }

    /// <summary>
    /// Overwrites the characterization fields of an existing profile with Plataforma's. The profile keeps its id and its
    /// game state; the gender, level and sector go through their setters so the old legacy fields can't leak back.
    /// </summary>
    public static void ApplyTo(UserData existing, UserData fromPlataforma)
    {
        existing.pin = fromPlataforma.pin;
        existing.id_proyecto = fromPlataforma.id_proyecto;
        existing.edad = fromPlataforma.edad;
        existing.grado = fromPlataforma.grado;
        existing.gender = fromPlataforma.gender;
        existing.level = fromPlataforma.level;
        existing.schoolSector = fromPlataforma.schoolSector;
        existing.lugar_nacimiento = fromPlataforma.lugar_nacimiento;
        existing.NormalizeFields();
    }

    public class ProfileResult
    {
        public bool ok;
        public bool projectMissing;
        public UserData profile;
        public bool created;
        /// <summary>The profile was found in Firestore (not only on this tablet).</summary>
        public bool onServer;
    }

    /// <summary>
    /// Checks the project exists and finds (or creates) the launch's profile: first in Firestore by project + pin, then in
    /// this tablet's profiles not uploaded yet, else a new one.
    /// Nothing is written to Firestore here.
    /// </summary>
    public static IEnumerator ResolveProfile(PlataformaClient.Launch launch, Action<ProfileResult> done)
    {
        var db = FirebaseFirestore.DefaultInstance;
        var fromPlataforma = FromParticipant(launch.id_proyecto, launch.participant);

        var projectTask = db.Collection("proyectos").Document(launch.id_proyecto).GetSnapshotAsync(Source.Server);
        yield return new WaitUntil(() => projectTask.IsCompleted);
        if (projectTask.IsFaulted || projectTask.IsCanceled)
        {
            Debug.LogError("Plataforma: couldn't read the project: " + projectTask.Exception?.GetBaseException().Message);
            done(new ProfileResult { ok = false });
            yield break;
        }
        if (!projectTask.Result.Exists)
        {
            Debug.LogWarning($"Plataforma: project {launch.id_proyecto} doesn't exist in the CMS");
            done(new ProfileResult { ok = false, projectMissing = true });
            yield break;
        }

        var query = db.Collection(DataIds.usersCollection)
            .WhereEqualTo("id_proyecto", launch.id_proyecto)
            .WhereEqualTo("pin", launch.participant.pin)
            .GetSnapshotAsync(Source.Server);
        yield return new WaitUntil(() => query.IsCompleted);
        if (query.IsFaulted || query.IsCanceled)
        {
            Debug.LogError("Plataforma: couldn't look the profile up: " + query.Exception?.GetBaseException().Message);
            done(new ProfileResult { ok = false });
            yield break;
        }

        UserData profile = null;
        //Profiles carry no date and the Unity SDK doesn't expose the document's update time, so duplicates (old data the
        //registration should have prevented) are resolved by document id, which at least always picks the same one
        var matches = new System.Collections.Generic.List<DocumentSnapshot>(query.Result.Documents);
        matches.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        if (matches.Count > 1)
            Debug.LogWarning($"Plataforma: {matches.Count} profiles with pin {launch.participant.pin} in project {launch.id_proyecto}, using {matches[0].Id}");
        if (matches.Count > 0)
        {
            try
            {
                profile = matches[0].ConvertTo<UserData>();
                profile.AdoptLegacyFields(matches[0]);
            }
            catch (Exception e)
            {
                Debug.LogError("Plataforma: unreadable profile " + matches[0].Id + ": " + e.Message);
                done(new ProfileResult { ok = false });
                yield break;
            }
        }
        //A profile created on this tablet that hasn't been uploaded yet
        if (profile == null)
            profile = UserDataManager.Instance.usersDatas.Find(x => x.id_proyecto == launch.id_proyecto && x.pin == launch.participant.pin);

        var onServer = matches.Count > 0;
        var created = profile == null;
        if (created) profile = fromPlataforma;
        else ApplyTo(profile, fromPlataforma);
        done(new ProfileResult { ok = true, profile = profile, created = created, onServer = onServer });
    }
}
