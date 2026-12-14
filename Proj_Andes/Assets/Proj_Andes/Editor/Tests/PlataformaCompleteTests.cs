using System;
using NUnit.Framework;
using S = PlataformaClient.Status;
using O = PlataformaSession.CompleteOutcome;

// What the app does with a launch after Plataforma answers /complete, and which finished_at it sends.
public class PlataformaCompleteTests
{
    [TestCase(S.Ok, O.Completed)]
    [TestCase(S.UnknownLaunch, O.Rejected)]   //Plataforma's 404 for an expired launch
    [TestCase(S.LaunchMismatch, O.Rejected)]
    [TestCase(S.BadSeal, O.Rejected)]
    [TestCase(S.NoConnection, O.Retry)]
    [TestCase(S.PlataformaError, O.Retry)]
    [TestCase(S.NotConfigured, O.Retry)]
    [TestCase(S.BadRequest, O.Retry)]         //a bug of ours never deletes the children's data
    [TestCase(S.Unexpected, O.Retry)]
    public void Outcome(S status, O expected) => Assert.AreEqual(expected, PlataformaSession.OutcomeFor(status));

    [Test]
    public void StatusOfThe404AnswerIsUnknownLaunch() =>
        Assert.AreEqual(S.UnknownLaunch, PlataformaClient.StatusFor(404, "{\"error\":\"unknown_launch\"}", false));

    static readonly DateTime Now = new DateTime(2026, 12, 14, 16, 0, 0, DateTimeKind.Utc);
    static HeldLaunch Held(string last) => new HeldLaunch { lastFinishedAtUtc = last };

    [Test]
    public void ClosingRightAfterTheSessionSendsNow() =>
        Assert.AreEqual(Now, PlataformaSession.FinishedAtFor(Held("2026-12-14T15:00:00Z"), closingNow: true, Now));

    [Test]
    public void CompletingLaterSendsWhenTheLastSessionFinished()
    {
        var at = PlataformaSession.FinishedAtFor(Held("2026-12-14T15:00:00Z"), closingNow: false, Now);
        Assert.AreEqual(new DateTime(2026, 12, 14, 15, 0, 0, DateTimeKind.Utc), at);
        Assert.AreEqual(DateTimeKind.Utc, at.Kind);
        Assert.AreEqual("2026-12-14T15:00:00Z", PlataformaClient.CompleteBody(new PlataformaClient.Launch(), at)["finished_at"].ToString());
    }

    [Test]
    public void WithoutAFinishTimeItSendsNow() =>
        Assert.AreEqual(Now, PlataformaSession.FinishedAtFor(Held(null), closingNow: false, Now));

    static HeldLaunch WithFinished(bool finished)
    {
        var h = new HeldLaunch();
        h.sessionIds.Add("s1");
        if (finished) h.finishedSessionIds.Add("s1");
        return h;
    }

    [TestCase(true, true, false, PlataformaSession.HeldAction.Wait)]       //Historias between stories: the popup decides
    [TestCase(false, true, false, PlataformaSession.HeldAction.Wait)]      //a story was started and left: nothing to report yet
    [TestCase(true, false, false, PlataformaSession.HeldAction.Complete)]  //Juegos right after its session
    [TestCase(false, false, false, PlataformaSession.HeldAction.Wait)]     //Juegos session still to be played
    [TestCase(true, true, true, PlataformaSession.HeldAction.Complete)]    //app reopened with finished stories
    [TestCase(true, false, true, PlataformaSession.HeldAction.Complete)]   //app reopened after a finished Juegos session
    [TestCase(false, true, true, PlataformaSession.HeldAction.Discard)]    //app reopened, nothing was finished
    [TestCase(false, false, true, PlataformaSession.HeldAction.Discard)]
    public void WhatTheStartScreenDoes(bool finished, bool narrativeApp, bool notInProgress, PlataformaSession.HeldAction expected) =>
        Assert.AreEqual(expected, PlataformaSession.ActionFor(WithFinished(finished), isTheLaunchInProgress: !notInProgress, narrativeApp));
}
