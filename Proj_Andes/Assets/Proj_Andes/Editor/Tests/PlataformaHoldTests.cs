using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

// A Plataforma launch's sessions and profile stay on the tablet, not uploaded, until the launch is completed; the hold
// survives the app being closed, and discarding a launch deletes only what it left.
public class PlataformaHoldTests
{
    static readonly string[] Keys =
    {
        "PlataformaHeldLaunches", DatabaseManager.UserDatasJSONKey, DatabaseManager.pendingUserJSONKey,
        DatabaseManager.pendingSessionsJSONKey, DatabaseManager.localOnlyUsersJSONKey,
    };

    Dictionary<string, string> savedPrefs;
    List<UserData> savedUsers, savedPending;
    Dictionary<string, Dictionary<string, Dictionary<string, object>>> savedSessions, savedAnalytics;

    [SetUp]
    public void SetUp()
    {
        //The editor's real local save is kept aside and restored afterwards
        savedPrefs = new Dictionary<string, string>();
        foreach (var key in Keys) if (PlayerPrefs.HasKey(key)) savedPrefs[key] = PlayerPrefs.GetString(key);
        PlayerPrefs.DeleteKey("PlataformaHeldLaunches");
        PlataformaLaunchStore.ReloadForTests();
        savedUsers = DatabaseManager.userDatas; DatabaseManager.userDatas = new List<UserData>();
        savedPending = DatabaseManager.pendingUserDatasToUpload; DatabaseManager.pendingUserDatasToUpload = new List<UserData>();
        savedSessions = DatabaseManager.pendingSessionsToUpload; DatabaseManager.pendingSessionsToUpload = new Dictionary<string, Dictionary<string, Dictionary<string, object>>>();
        savedAnalytics = UserDataManager.userAnayticsPerGame; UserDataManager.userAnayticsPerGame = new Dictionary<string, Dictionary<string, Dictionary<string, object>>>();
    }

    [TearDown]
    public void TearDown()
    {
        PlataformaSession.End();
        foreach (var key in Keys)
        {
            if (savedPrefs.TryGetValue(key, out var value)) PlayerPrefs.SetString(key, value);
            else PlayerPrefs.DeleteKey(key);
        }
        PlayerPrefs.Save();
        PlataformaLaunchStore.ReloadForTests();
        DatabaseManager.userDatas = savedUsers;
        DatabaseManager.pendingUserDatasToUpload = savedPending;
        DatabaseManager.pendingSessionsToUpload = savedSessions;
        UserDataManager.userAnayticsPerGame = savedAnalytics;
    }

    static PlataformaClient.Launch Launch(long id = 21) => new PlataformaClient.Launch
    {
        launch_id = id, id_proyecto = "0272", seal = "s", minisel_app = "historias",
        participant = new PlataformaClient.Participant { pin = "48213907" },
    };

    static UserData Profile(string id = "p1") => new UserData { id_jugador = id, id_proyecto = "0272", pin = "48213907" };

    static Dictionary<string, object> Doc(string session) => new Dictionary<string, object> { [DataIds.TestID] = session };

    static void Queue(string collection, string docId, string session)
    {
        if (!DatabaseManager.pendingSessionsToUpload.TryGetValue(collection, out var docs))
            DatabaseManager.pendingSessionsToUpload[collection] = docs = new Dictionary<string, Dictionary<string, object>>();
        docs[docId] = Doc(session);
    }

    [Test]
    public void HeldSessionsAreLeftOutOfTheUpload()
    {
        Queue(DataIds.test, "launched", "launched");
        Queue(DataIds.test, "normal", "normal");
        Queue(DataIds.heartsAndStarsGame, "h1", "launched");
        Queue(DataIds.heartsAndStarsGame, "h2", "normal");

        var upload = PlataformaLaunchStore.WithoutSessions(DatabaseManager.pendingSessionsToUpload, new HashSet<string> { "launched" });
        CollectionAssert.AreEquivalent(new[] { "normal" }, upload[DataIds.test].Keys);
        CollectionAssert.AreEquivalent(new[] { "h2" }, upload[DataIds.heartsAndStarsGame].Keys);
        Assert.AreEqual(2, DatabaseManager.pendingSessionsToUpload[DataIds.test].Count, "the queue itself is untouched");
    }

    [Test]
    public void LaunchSessionsAndProfileAreHeldAndSurviveARestart()
    {
        PlataformaSession.BeginAndHold(Launch(), Profile(), profileOnServer: false);
        PlataformaLaunchStore.AddSessionToCurrent("s1");
        PlataformaLaunchStore.MarkFinishedInCurrent("s1", new System.DateTime(2026, 12, 14, 15, 0, 0, System.DateTimeKind.Utc));
        Assert.AreEqual(1, DatabaseManager.pendingUserDatasToUpload.Count, "the profile is kept with the pending ones");

        //The app is closed and opened again
        PlataformaSession.End();
        PlataformaLaunchStore.ReloadForTests();
        var held = PlataformaLaunchStore.Find(21);
        Assert.IsNotNull(held);
        Assert.AreEqual("p1", held.profileId);
        Assert.AreEqual("s", held.launch.seal, "the seal is kept for /complete");
        CollectionAssert.AreEqual(new[] { "s1" }, held.finishedSessionIds);
        Assert.AreEqual("2026-12-14T15:00:00Z", held.lastFinishedAtUtc);
        Assert.IsTrue(PlataformaLaunchStore.IsHeldSession("s1"));
        Assert.IsTrue(PlataformaLaunchStore.IsHeldProfile("p1"));
    }

    [Test]
    public void SessionsOfOtherChildrenOrWithoutLaunchAreNotHeld()
    {
        PlataformaLaunchStore.AddSessionToCurrent("no-launch");
        Assert.IsFalse(PlataformaLaunchStore.IsHeldSession("no-launch"));
        PlataformaSession.BeginAndHold(Launch(), Profile(), profileOnServer: false);
        PlataformaLaunchStore.MarkFinishedInCurrent("never-started", System.DateTime.UtcNow);
        Assert.IsFalse(PlataformaLaunchStore.Find(21).HasFinishedSessions);
    }

    [Test]
    public void ReopeningTheSameLaunchKeepsItsSessions()
    {
        PlataformaSession.BeginAndHold(Launch(), Profile(), profileOnServer: false);
        PlataformaLaunchStore.AddSessionToCurrent("s1");
        PlataformaSession.BeginAndHold(Launch(), Profile(), profileOnServer: false);
        Assert.IsTrue(PlataformaLaunchStore.IsHeldSession("s1"));
        Assert.AreEqual(1, PlataformaLaunchStore.All.Count);
    }

    [Test]
    public void ReleaseLetsTheDataUpload()
    {
        PlataformaSession.BeginAndHold(Launch(), Profile(), profileOnServer: false);
        PlataformaLaunchStore.AddSessionToCurrent("s1");
        PlataformaLaunchStore.Release(21);
        Assert.IsFalse(PlataformaLaunchStore.IsHeldSession("s1"));
        Assert.IsFalse(PlataformaLaunchStore.IsHeldProfile("p1"));
        PlataformaLaunchStore.ReloadForTests();
        Assert.AreEqual(0, PlataformaLaunchStore.All.Count);
    }

    [Test]
    public void DiscardDeletesTheLaunchDataAndANewProfile()
    {
        var profile = Profile();
        DatabaseManager.userDatas.Add(profile);
        DatabaseManager.userDatas.Add(Profile("other"));
        PlataformaSession.BeginAndHold(Launch(), profile, profileOnServer: false);
        PlataformaLaunchStore.AddSessionToCurrent("s1");
        Queue(DataIds.test, "s1", "s1");
        Queue(DataIds.test, "normal", "normal");

        PlataformaSession.DiscardHeld(PlataformaLaunchStore.Find(21));
        Assert.IsFalse(PlataformaSession.IsActive);
        Assert.AreEqual(0, PlataformaLaunchStore.All.Count);
        CollectionAssert.AreEquivalent(new[] { "normal" }, DatabaseManager.pendingSessionsToUpload[DataIds.test].Keys);
        Assert.AreEqual(0, DatabaseManager.pendingUserDatasToUpload.Count);
        CollectionAssert.AreEquivalent(new[] { "other" }, DatabaseManager.userDatas.ConvertAll(x => x.id_jugador));
    }

    [Test]
    public void DiscardKeepsAProfileThatIsInFirestore()
    {
        var profile = Profile();
        DatabaseManager.userDatas.Add(profile);
        PlataformaSession.BeginAndHold(Launch(), profile, profileOnServer: true);
        PlataformaSession.DiscardHeld(PlataformaLaunchStore.Find(21));
        Assert.AreEqual(1, DatabaseManager.userDatas.Count, "it stays in the list (its server copy comes back on reload)");
        Assert.AreEqual(0, DatabaseManager.pendingUserDatasToUpload.Count, "but Plataforma's overwrite is never uploaded");
    }

    [Test]
    public void DiscardKeepsTheProfileWhenAnotherLaunchOfTheSameChildHoldsIt()
    {
        var profile = Profile();
        DatabaseManager.userDatas.Add(profile);
        PlataformaSession.BeginAndHold(Launch(21), profile, profileOnServer: false);
        PlataformaSession.BeginAndHold(Launch(22), profile, profileOnServer: false);
        PlataformaSession.DiscardHeld(PlataformaLaunchStore.Find(21));
        Assert.AreEqual(1, DatabaseManager.userDatas.Count);
        Assert.AreEqual(1, DatabaseManager.pendingUserDatasToUpload.Count);
        Assert.IsTrue(PlataformaSession.IsActive, "launch 22 is still the one in progress");
    }

    [Test]
    public void FinishedStoriesOfTheLaunchAreRemembered()
    {
        PlataformaSession.BeginAndHold(Launch(), Profile(), profileOnServer: false);
        PlataformaLaunchStore.AddSessionToCurrent("story2", narrative: 2);
        PlataformaLaunchStore.AddSessionToCurrent("story1-cut", narrative: 1);
        PlataformaLaunchStore.MarkFinishedInCurrent("story2", System.DateTime.UtcNow);
        PlataformaLaunchStore.ReloadForTests();
        var held = PlataformaLaunchStore.Find(21);
        CollectionAssert.AreEqual(new[] { 2 }, held.finishedNarratives, "only a story that reached its closing screen counts");
        Assert.AreEqual(1, held.sessionNarratives["story1-cut"]);
    }

    [Test]
    public void CompletingDeletesTheStoryLeftUnfinished()
    {
        PlataformaSession.BeginAndHold(Launch(), Profile(), profileOnServer: false);
        PlataformaLaunchStore.AddSessionToCurrent("done", narrative: 1);
        PlataformaLaunchStore.AddSessionToCurrent("cut", narrative: 2);
        PlataformaLaunchStore.MarkFinishedInCurrent("done", System.DateTime.UtcNow);
        Queue(DataIds.test, "done", "done");
        Queue(DataIds.test, "cut", "cut");
        Queue(DataIds.test, "normal", "normal");

        PlataformaSession.ReleaseCompleted(PlataformaLaunchStore.Find(21));
        CollectionAssert.AreEquivalent(new[] { "done", "normal" }, DatabaseManager.pendingSessionsToUpload[DataIds.test].Keys);
        Assert.IsFalse(PlataformaSession.IsActive);
        Assert.IsFalse(PlataformaLaunchStore.IsHeldProfile("p1"), "the profile uploads with its sessions");
    }
}
