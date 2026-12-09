using System;
using NUnit.Framework;

// The app maps every CMS answer to a status and only starts a launch that has a project, a pin and a seal.
public class PlataformaClientTests
{
    const string JuegosRedeem = "{\"launch_id\":22,\"minisel_app\":\"juegos\",\"id_proyecto\":\"0272\",\"participant\":{\"pin\":\"48213907\",\"genero\":\"masculino\",\"gen_cod\":0,\"edad\":12,\"grado\":9,\"nivel\":\"superior\",\"nivel_cod\":4,\"sector\":\"privado rural\",\"sector_cod\":3,\"lugar_nacimiento\":\"Bogota\"},\"seal\":\"abc\"}";
    //As staging answered for historias: text only, no codes nor birthplace
    const string HistoriasRedeem = "{\"launch_id\":21,\"minisel_app\":\"historias\",\"id_proyecto\":\"0272\",\"participant\":{\"pin\":\"48213907\",\"genero\":\"femenino\",\"edad\":12,\"grado\":9,\"nivel\":\"secundaria\",\"sector\":\"publico urbano\"},\"seal\":\"abc\"}";

    [Test]
    public void ParsesAFullLaunch()
    {
        var launch = PlataformaClient.ParseLaunch(JuegosRedeem);
        Assert.AreEqual(22, launch.launch_id);
        Assert.AreEqual("0272", launch.id_proyecto);
        Assert.AreEqual("48213907", launch.participant.pin);
        Assert.AreEqual(0, launch.participant.gen_cod);
        Assert.AreEqual(3, launch.participant.sector_cod);
        Assert.AreEqual("Bogota", launch.participant.lugar_nacimiento);
    }

    [Test]
    public void MissingCodesStayNull()
    {
        var p = PlataformaClient.ParseLaunch(HistoriasRedeem).participant;
        Assert.AreEqual("femenino", p.genero);
        Assert.IsNull(p.gen_cod);
        Assert.IsNull(p.nivel_cod);
        Assert.IsNull(p.sector_cod);
        Assert.IsNull(p.lugar_nacimiento);
        Assert.AreEqual(12, p.edad);
    }

    [TestCase("{\"launch_id\":22,\"id_proyecto\":\"0272\",\"participant\":{\"pin\":\"1\"}}")] //no seal
    [TestCase("{\"launch_id\":22,\"id_proyecto\":\"\",\"participant\":{\"pin\":\"1\"},\"seal\":\"s\"}")]
    [TestCase("{\"launch_id\":22,\"id_proyecto\":\"0272\",\"participant\":{},\"seal\":\"s\"}")]
    [TestCase("{\"id_proyecto\":\"0272\",\"participant\":{\"pin\":\"1\"},\"seal\":\"s\"}")]
    [TestCase("not json")]
    [TestCase("")]
    public void RejectsIncompleteLaunches(string json) => Assert.IsNull(PlataformaClient.ParseLaunch(json));

    [TestCase(200, "{}", false, PlataformaClient.Status.Ok)]
    [TestCase(0, null, true, PlataformaClient.Status.NoConnection)]
    [TestCase(0, null, false, PlataformaClient.Status.NoConnection)]
    [TestCase(404, "{\"error\":\"invalid_token\"}", false, PlataformaClient.Status.InvalidToken)]
    [TestCase(410, "{\"error\":\"token_used_or_expired\"}", false, PlataformaClient.Status.TokenUsedOrExpired)]
    [TestCase(409, "{\"error\":\"wrong_app\"}", false, PlataformaClient.Status.WrongApp)]
    [TestCase(404, "{\"error\":\"unknown_launch\"}", false, PlataformaClient.Status.UnknownLaunch)]
    [TestCase(409, "{\"error\":\"launch_mismatch\"}", false, PlataformaClient.Status.LaunchMismatch)]
    [TestCase(403, "{\"error\":\"bad_seal\"}", false, PlataformaClient.Status.BadSeal)]
    [TestCase(400, "{\"error\":\"bad_request\"}", false, PlataformaClient.Status.BadRequest)]
    [TestCase(502, "{\"error\":\"plataforma_error\"}", false, PlataformaClient.Status.PlataformaError)]
    [TestCase(503, "{\"error\":\"not_configured\"}", false, PlataformaClient.Status.NotConfigured)]
    [TestCase(500, "<html>oops</html>", false, PlataformaClient.Status.Unexpected)]
    public void MapsAnswers(long code, string body, bool connectionFailed, PlataformaClient.Status expected) =>
        Assert.AreEqual(expected, PlataformaClient.StatusFor(code, body, connectionFailed));

    [Test]
    public void CompleteSendsTheSealedLaunchInUtc()
    {
        var launch = PlataformaClient.ParseLaunch(JuegosRedeem);
        var local = new DateTime(2026, 12, 9, 10, 5, 7, DateTimeKind.Local);
        var body = PlataformaClient.CompleteBody(launch, local);
        Assert.AreEqual(22, (long)body["launch_id"]);
        Assert.AreEqual("0272", (string)body["id_proyecto"]);
        Assert.AreEqual("48213907", (string)body["pin"]);
        Assert.AreEqual("juegos", (string)body["app"]);
        Assert.AreEqual("abc", (string)body["seal"]);
        Assert.AreEqual(local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), (string)body["finished_at"]);
    }
}
