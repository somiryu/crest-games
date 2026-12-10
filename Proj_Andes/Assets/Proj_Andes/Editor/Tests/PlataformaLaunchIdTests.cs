using System.Collections.Generic;
using NUnit.Framework;

// The "prueba" document of a session launched from Plataforma carries its launch_id; any other session doesn't have the field.
public class PlataformaLaunchIdTests
{
    static PlataformaClient.Launch Launch() => new PlataformaClient.Launch
    {
        launch_id = 21, id_proyecto = "0272", seal = "s",
        participant = new PlataformaClient.Participant { pin = "48213907" },
    };

    static UserData Player(string project = "0272", string pin = "48213907") => new UserData { id_proyecto = project, pin = pin };

    [TearDown]
    public void TearDown() => PlataformaSession.End();

    [Test]
    public void LaunchedSessionGetsTheLaunchId()
    {
        PlataformaSession.Begin(Launch());
        var doc = new Dictionary<string, object>();
        PlataformaSession.AddLaunchIdTo(doc, Player());
        Assert.AreEqual(21L, doc[DataIds.launchId]);
    }

    [Test]
    public void NormalSessionHasNoField()
    {
        var doc = new Dictionary<string, object>();
        PlataformaSession.AddLaunchIdTo(doc, Player());
        Assert.IsFalse(doc.ContainsKey(DataIds.launchId));
    }

    [Test]
    public void AnotherChildDuringALaunchHasNoField()
    {
        PlataformaSession.Begin(Launch());
        var otherPin = new Dictionary<string, object>();
        PlataformaSession.AddLaunchIdTo(otherPin, Player(pin: "1234"));
        var otherProject = new Dictionary<string, object>();
        PlataformaSession.AddLaunchIdTo(otherProject, Player(project: "0300"));
        Assert.IsFalse(otherPin.ContainsKey(DataIds.launchId));
        Assert.IsFalse(otherProject.ContainsKey(DataIds.launchId));
    }
}
