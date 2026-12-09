using UnityEngine;

/// <summary>
/// Where the MiniSEL CMS is, which bridges the app with Uniandes' Plataforma (the Plataforma API key lives there,
/// never in the app). Loaded from Resources/PlataformaSettings.
/// </summary>
[CreateAssetMenu(fileName = "PlataformaSettings", menuName = "GameSequencesList/PlataformaSettings")]
public class PlataformaSettings : ScriptableObject
{
    public const string ResourcePath = "PlataformaSettings";

    [Tooltip("Used in the Unity editor: the CMS dev server on this machine")]
    public string editorCmsUrl = "http://localhost:5173";
    [Tooltip("Used by development builds on a tablet: the CMS dev server on the LAN, e.g. http://192.168.1.20:5173 (run it with --host)")]
    public string developmentCmsUrl = "";
    [Tooltip("Used by release builds")]
    public string releaseCmsUrl = "https://minisel.uniandes.edu.co";

    static PlataformaSettings current;
    public static PlataformaSettings Current
    {
        get
        {
            if (current == null) current = Resources.Load<PlataformaSettings>(ResourcePath);
            if (current == null)
            {
                Debug.LogError("No PlataformaSettings in Resources, using the defaults");
                current = CreateInstance<PlataformaSettings>();
            }
            return current;
        }
    }

    /// <summary>The CMS base URL for this kind of build, without a trailing slash (empty if not configured).</summary>
    public string CmsBaseUrl
    {
        get
        {
            var url = Application.isEditor ? editorCmsUrl : Debug.isDebugBuild ? developmentCmsUrl : releaseCmsUrl;
            return (url ?? string.Empty).Trim().TrimEnd('/');
        }
    }
}
