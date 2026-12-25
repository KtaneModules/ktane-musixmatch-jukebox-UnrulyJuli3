using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using wawa.Extensions;
using wawa.Modules;

public sealed class MusixmatchJukebox : ModdedModule
{
    [SerializeField]
    private Text _titleText;

    [SerializeField]
    private Text _artistText;

    [SerializeField]
    private KMSelectable[] _buttons;

    [SerializeField]
    private Renderer[] _renderers;

    [SerializeField]
    private Text[] _texts;

    [SerializeField]
    private RawImage _cover;

    [SerializeField]
    private string _endpointUrl;

    private bool _isError;

    private bool _isReady;

    private int[] _solution;

    private int _solutionProgress;

    private void Start()
    {
        foreach (var text in _texts)
            text.text = "";

        _titleText.text = "--";
        _artistText.text = "--";
        _cover.enabled = false;

        for (int i = 0; i < _buttons.Length; i++)
        {
            int j = i;
            _buttons[i].Add(onInteract: () => HandleInteract(j));
        }

        StartCoroutine(FetchLyrics());
    }

    private void HandleInteract(int index)
    {
        Shake(_buttons[index], 1f, Sound.ButtonPress);

        if (Status.IsSolved)
            return;

        if (_isError)
        {
            Solve();
            return;
        }

        if (_isReady)
        {
            if (index == _solution[_solutionProgress])
            {
                Play("recordScratch1");
                _renderers[index].material.SetFloat("_Blend", 1f);

                _solutionProgress++;
                if (_solutionProgress >= _solution.Length)
                {
                    Solve();
                }
            }
            else
            {
                Strike();
            }
        }
    }

    private void OnError()
    {
        _isError = true;
        _titleText.text = "Connection error!";
        _artistText.text = "";
        foreach (var text in _texts)
            text.text = "Press any button to solve";
    }

    private void OnLoaded(JToken body)
    {
        var title = body.Value<string>("name");
        var artist = body.Value<string>("artist");
        var lyrics = body["lyrics"].ToObject<string[]>();
        var words = body["words"].ToObject<string[]>();

        Log($"The selected song is {title} by {artist}");
        _titleText.text = title;
        _artistText.text = artist;

        LogLower("Full lyrics:");
        foreach (var lyric in lyrics)
            LogLower(lyric);

        // `words` returned by the server are already filtered and sorted
        // (that is, unique in order of appearance)

        var list = new List<string>(words);
        var chosen = new List<string>();

        for (int i = 0; i < _texts.Length; i++)
        {
            var word = list.PickRandom();
            chosen.Add(word);
            list.Remove(word);
            _texts[i].text = word;
        }

        _solution = Enumerable.Range(0, chosen.Count)
            .OrderBy(index => Array.IndexOf(words, chosen[index]))
            .ToArray();

        Log($"The chosen words are {chosen.Join(", ")}");
        Log($"The solution is {_solution.Select(i => chosen[i]).Join(" -> ")}");

        _isReady = true;

        StartCoroutine(LoadCover(body.Value<string>("cover")));
    }

    private IEnumerator FetchLyrics()
    {
        int maxAttempts = 5;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            Log($"Fetching lyrics ({attempt}/{maxAttempts})");

            using (var req = UnityWebRequest.Get(_endpointUrl))
            {
                yield return req.SendWebRequest();

                if (req.isHttpError || req.isNetworkError)
                {
                    Log($"Failed to get lyrics: {req.responseCode} {req.error}");
                    try
                    {
                        var data = JObject.Parse(req.downloadHandler.text);
                        Log($"Failed to get lyrics: {data.Value<string>("message")}");
                    }
                    catch { }
                }
                else
                {
                    OnLoaded(JObject.Parse(req.downloadHandler.text));
                    yield break;
                }
            }
        }

        OnError();
    }

    private IEnumerator LoadCover(string url)
    {
        using (UnityWebRequest req = UnityWebRequestTexture.GetTexture(url))
        {
            yield return req.SendWebRequest();

            if (req.isNetworkError || req.isHttpError)
            {
                Log($"Failed to load cover image: {req.responseCode} {req.error}");
            }
            else
            {
                _cover.texture = DownloadHandlerTexture.GetContent(req);
                _cover.enabled = true;
            }
        }
    }

    private string TwitchHelpMessage = "!{0} 123";

    private KMSelectable[] ProcessTwitchCommand(string command)
    {
        var values = command
            .Where(char.IsDigit)
            .Select(c => c - '0')
            .ToList();

        var target = new HashSet<int> { 1, 2, 3 };

        if (values.Count != target.Count)
            // throw new FormatException($"Expected exactly {target.Count} values.");
            return null;

        if (!target.SetEquals(values))
            // throw new FormatException("Values should be 1-3.");
            return null;

        return values
            .Select(value => _buttons[value - 1])
            .ToArray();
    }

    private IEnumerator TwitchHandleForcedSolve()
    {
        yield return new WaitUntil(() => _isReady || _isError);

        if (_isError)
        {
            HandleInteract(0);
            yield break;
        }

        while (_solutionProgress < _solution.Length)
        {
            HandleInteract(_solution[_solutionProgress]);
            yield return new WaitForSeconds(0.2f);
        }
    }
}
