using UnityEditor;
using UnityEngine;

/// <summary>
/// Simulates Plataforma opening the app with a deep link, in Play mode. The token is kept in EditorPrefs
/// (this machine only), never in the project.
/// </summary>
public class PlataformaLinkSimulator : EditorWindow
{
    const string TokenKey = "PlataformaLinkSimulator.Token";

    [MenuItem("Hi Hat Games/QA/Simular enlace de Plataforma")]
    static void Open() => GetWindow<PlataformaLinkSimulator>("Enlace Plataforma");

    void OnGUI()
    {
        var scheme = AppFlavor.Current.deepLinkScheme;
        EditorGUILayout.LabelField("App activa", AppFlavor.Current.productName);
        EditorGUILayout.LabelField("Esquema", string.IsNullOrEmpty(scheme) ? "(sin esquema)" : scheme);

        var token = EditorPrefs.GetString(TokenKey, "");
        var newToken = EditorGUILayout.TextField("Token", token);
        if (newToken != token) EditorPrefs.SetString(TokenKey, newToken);

        var url = $"{scheme}://{PlataformaDeepLink.PlayAction}?{PlataformaDeepLink.TokenParameter}={newToken}";
        EditorGUILayout.SelectableLabel(url);

        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || string.IsNullOrEmpty(scheme)))
        {
            if (GUILayout.Button("Abrir enlace")) PlataformaDeepLink.Receive(url);
        }
        if (!EditorApplication.isPlaying) EditorGUILayout.HelpBox("Entra a Play para simular el enlace.", MessageType.Info);
    }

    void OnInspectorUpdate() => Repaint();
}
