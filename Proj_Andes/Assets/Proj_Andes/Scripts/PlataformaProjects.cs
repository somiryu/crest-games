using System;
using System.Collections;
using System.Collections.Generic;
using Firebase.Firestore;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// The projects marked "Proyecto de Plataforma" in the CMS. Their children are only played through Plataforma's links:
/// they can't be registered or chosen by hand. The list is read whenever the start screen has internet and kept on the
/// tablet, so the block also works offline (a tablet that never read it allows everything).
/// </summary>
public static class PlataformaProjects
{
    const string Key = "PlataformaProjectCodes";
    public const string BlockedMessage = "Este proyecto se aplica desde Plataforma. Abre la actividad con el enlace de Plataforma.";

    static HashSet<string> codes;

    public static bool IsPlataforma(string projectCode)
    {
        if (string.IsNullOrWhiteSpace(projectCode)) return false;
        EnsureLoaded();
        return codes.Contains(projectCode.Trim());
    }

    /// <summary>Reads the marked projects from Firestore and keeps them; on failure the last known list stays.</summary>
    public static IEnumerator Refresh(float timeoutSeconds)
    {
        var task = FirebaseFirestore.DefaultInstance.Collection("proyectos").WhereEqualTo("plataforma", true).GetSnapshotAsync(Source.Server);
        var start = Time.realtimeSinceStartup;
        while (!task.IsCompleted && Time.realtimeSinceStartup - start < timeoutSeconds) yield return null;
        if (!task.IsCompleted || task.IsFaulted || task.IsCanceled)
        {
            Debug.LogWarning("Plataforma: couldn't read the Plataforma projects, keeping the last known list: " + task.Exception?.GetBaseException().Message);
            yield break;
        }
        var found = new List<string>();
        foreach (var doc in task.Result.Documents) found.Add(doc.Id);
        Set(found);
    }

    /// <summary>Replaces the known list (and saves it on the tablet).</summary>
    public static void Set(IEnumerable<string> projectCodes)
    {
        codes = new HashSet<string>();
        foreach (var code in projectCodes) if (!string.IsNullOrWhiteSpace(code)) codes.Add(code.Trim());
        PlayerPrefs.SetString(Key, JsonConvert.SerializeObject(new List<string>(codes)));
        PlayerPrefs.Save();
    }

    static void EnsureLoaded()
    {
        if (codes != null) return;
        codes = new HashSet<string>();
        if (!PlayerPrefs.HasKey(Key)) return;
        try
        {
            var saved = JsonConvert.DeserializeObject<List<string>>(PlayerPrefs.GetString(Key));
            if (saved != null) codes.UnionWith(saved);
        }
        catch (Exception e)
        {
            Debug.LogError("Plataforma: couldn't read the saved Plataforma projects: " + e.Message);
        }
    }

    /// <summary>Tests only: forgets the in-memory copy so the next access reads PlayerPrefs again.</summary>
    public static void ReloadForTests() => codes = null;
}
