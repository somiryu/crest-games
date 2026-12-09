using System;
using System.Collections;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Talks to the MiniSEL CMS routes that bridge with Plataforma: /api/plataforma/redeem and /api/plataforma/complete.
/// Coroutines; the callback always gets a result, never an exception.
/// </summary>
public static class PlataformaClient
{
    const int TimeoutSeconds = 20;
    public const string RedeemPath = "/api/plataforma/redeem";
    public const string CompletePath = "/api/plataforma/complete";

    public enum Status
    {
        Ok,
        NoConnection,       //the CMS couldn't be reached (no internet, wrong URL, timeout)
        InvalidToken,       //404 invalid_token
        TokenUsedOrExpired, //410 token_used_or_expired
        WrongApp,           //409 wrong_app: the link belongs to the other app
        UnknownLaunch,      //404 unknown_launch (complete)
        LaunchMismatch,     //409 launch_mismatch (complete)
        BadSeal,            //403 bad_seal (complete)
        BadRequest,         //400 bad_request: a bug on our side
        PlataformaError,    //502: Plataforma unreachable or answered something unexpected
        NotConfigured,      //503 or no CMS URL in this build
        Unexpected,         //anything else
    }

    /// <summary>The app name Plataforma uses for this build.</summary>
    public static string CurrentApp => AppFlavor.Current.isNarrativeApp ? "historias" : "juegos";

    [Serializable]
    public class Participant
    {
        //Codes are nullable: Plataforma may send only the text (seen in staging), the profile fills the rest
        public string pin;
        public string genero;
        public int? gen_cod;
        public int? edad;
        public int? grado;
        public string nivel;
        public int? nivel_cod;
        public string sector;
        public int? sector_cod;
        public string lugar_nacimiento;
    }

    [Serializable]
    public class Launch
    {
        public long launch_id;
        public string minisel_app;
        public string id_proyecto;
        public Participant participant;
        public string seal;
    }

    public class RedeemResult
    {
        public Status status;
        public Launch launch; //only when Ok
    }

    public class CompleteResult
    {
        public Status status;
        public string recordedAt; //only when Ok
    }

    public static IEnumerator Redeem(string token, Action<RedeemResult> done)
    {
        var body = new JObject { ["token"] = token, ["app"] = CurrentApp };
        yield return Post(RedeemPath, body, (code, text, connectionFailed) =>
        {
            var status = StatusFor(code, text, connectionFailed);
            Launch launch = null;
            if (status == Status.Ok)
            {
                launch = ParseLaunch(text);
                if (launch == null) status = Status.Unexpected;
            }
            done(new RedeemResult { status = status, launch = launch });
        });
    }

    public static IEnumerator Complete(Launch launch, DateTime finishedAtUtc, Action<CompleteResult> done)
    {
        var body = CompleteBody(launch, finishedAtUtc);
        yield return Post(CompletePath, body, (code, text, connectionFailed) =>
        {
            var status = StatusFor(code, text, connectionFailed);
            string recordedAt = null;
            if (status == Status.Ok)
            {
                //Kept as Plataforma wrote it (ISO 8601 UTC), not reparsed as a local date
                try { recordedAt = JsonConvert.DeserializeObject<JObject>(text, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None })["recorded_at"]?.ToString(); }
                catch { status = Status.Unexpected; }
            }
            done(new CompleteResult { status = status, recordedAt = recordedAt });
        });
    }

    public static JObject CompleteBody(Launch launch, DateTime finishedAtUtc) => new JObject
    {
        ["launch_id"] = launch.launch_id,
        ["id_proyecto"] = launch.id_proyecto,
        ["pin"] = launch.participant?.pin,
        ["app"] = launch.minisel_app,
        ["finished_at"] = finishedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
        ["seal"] = launch.seal,
    };

    static IEnumerator Post(string path, JObject body, Action<long, string, bool> done)
    {
        var baseUrl = PlataformaSettings.Current.CmsBaseUrl;
        if (string.IsNullOrEmpty(baseUrl))
        {
            Debug.LogError("Plataforma: no CMS URL for this build (PlataformaSettings)");
            done(503, "{\"error\":\"not_configured\"}", false);
            yield break;
        }
        using var request = new UnityWebRequest(baseUrl + path, UnityWebRequest.kHttpVerbPOST)
        {
            uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body.ToString(Formatting.None))),
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = TimeoutSeconds,
        };
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Accept", "application/json");
        yield return request.SendWebRequest();

        var connectionFailed = request.result == UnityWebRequest.Result.ConnectionError;
        if (connectionFailed) Debug.LogWarning($"Plataforma: {path} unreachable: {request.error}");
        done(request.responseCode, request.downloadHandler?.text, connectionFailed);
    }

    /// <summary>Maps the CMS answer to a status. Pure, so it can be tested.</summary>
    public static Status StatusFor(long httpCode, string body, bool connectionFailed)
    {
        if (connectionFailed || httpCode == 0) return Status.NoConnection;
        if (httpCode == 200) return Status.Ok;
        string error = null;
        try { error = JObject.Parse(body ?? "")["error"]?.ToString(); } catch { }
        switch (error)
        {
            case "invalid_token": return Status.InvalidToken;
            case "token_used_or_expired": return Status.TokenUsedOrExpired;
            case "wrong_app": return Status.WrongApp;
            case "unknown_launch": return Status.UnknownLaunch;
            case "launch_mismatch": return Status.LaunchMismatch;
            case "bad_seal": return Status.BadSeal;
            case "bad_request": return Status.BadRequest;
            case "plataforma_error": return Status.PlataformaError;
            case "not_configured": return Status.NotConfigured;
        }
        return Status.Unexpected;
    }

    /// <summary>The launch in a redeem answer, or null if it lacks what the app needs (launch, project, pin, seal).</summary>
    public static Launch ParseLaunch(string json)
    {
        try
        {
            var launch = JsonConvert.DeserializeObject<Launch>(json);
            if (launch == null || launch.launch_id <= 0) return null;
            if (string.IsNullOrEmpty(launch.id_proyecto) || string.IsNullOrEmpty(launch.seal)) return null;
            if (string.IsNullOrEmpty(launch.participant?.pin)) return null;
            return launch;
        }
        catch (Exception e)
        {
            Debug.LogWarning("Plataforma: unreadable redeem answer: " + e.Message);
            return null;
        }
    }

    /// <summary>What the applicator sees when a launch can't start.</summary>
    public static string MessageFor(Status status)
    {
        switch (status)
        {
            case Status.NoConnection: return "No hay conexión a internet. Revisa la conexión de la tableta y vuelve a abrir el enlace desde Plataforma.";
            case Status.InvalidToken: return "El enlace no es válido. Vuelve a abrir la actividad desde Plataforma.";
            case Status.TokenUsedOrExpired: return "El enlace ya fue usado o venció. Genera un nuevo lanzamiento desde Plataforma.";
            case Status.WrongApp: return AppFlavor.Current.isNarrativeApp
                ? "Este enlace es para MiniSEL Juegos, no para MiniSEL Historias."
                : "Este enlace es para MiniSEL Historias, no para MiniSEL Juegos.";
            case Status.PlataformaError: return "Plataforma no respondió correctamente. Intenta de nuevo en unos minutos.";
            default: return "No se pudo iniciar la actividad (" + status + "). Intenta de nuevo o avisa al equipo de MiniSEL.";
        }
    }
}
