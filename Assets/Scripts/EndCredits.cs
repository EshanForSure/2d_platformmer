using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The end credits: black screen, "THANKS FOR PLAYING", then the team, all in the Blasphemous fonts (the same ones the
/// menus and the boss banner use), and finally back to the main menu.
///
/// Built entirely in code like the pause menu, so no scene setup is needed:
///
///   yield return EndCredits.Run();                  // returns to "MainMenu"
///
/// CutsceneDirector plays it right after Eviterno's defeat cutscene.
/// </summary>
public static class EndCredits
{
    private struct Member
    {
        public string name, roll;
    }

    private static readonly Member[] team =
    {
        new Member { name = "Eshan Singh",   roll = "1/23/SET/BCS/300" },
        new Member { name = "Piyush Kapoor", roll = "1/23/SET/BCS/030" },
        new Member { name = "Saloni Sharma", roll = "1/23/SET/BCS/020" },
    };

    private const string TitleLine = "THANKS FOR PLAYING";
    private const string HeaderLine = "PROJECT DEVELOPED BY";

    public static IEnumerator Run(string returnScene = "MainMenu")
    {
        RectTransform root = MenuUi.MakeCanvas(null, "EndCredits", 31500);   // above the cutscene (31000), below SceneTransition (32000)
        Image black = MenuUi.MakeImage("Black", root, null, Color.black);
        MenuUi.Stretch(black.rectTransform, 0f);

        Color gold = MenuUi.Gold;
        Color goldLine = new Color(gold.r, gold.g, gold.b, 0.7f);

        // ---- "Thanks for playing"
        CanvasGroup title = MakeGroup(root, "ThanksGroup");
        Text thanks = MenuUi.MakeText("Thanks", title.transform, TitleLine, 120, MenuUi.TitleFont, TextAnchor.MiddleCenter, gold);
        MenuUi.Place(thanks.rectTransform, new Vector2(0f, 30f), new Vector2(1700f, 220f));
        Shade(thanks);
        Image thanksRule = MenuUi.MakeImage("Rule", title.transform, MenuUi.LineSprite, goldLine);
        MenuUi.Place(thanksRule.rectTransform, new Vector2(0f, -90f), new Vector2(900f, 14f));

        // ---- "Project developed by" + the team
        CanvasGroup header = MakeGroup(root, "HeaderGroup");
        Text by = MenuUi.MakeText("DevelopedBy", header.transform, HeaderLine, 50, MenuUi.TitleFont, TextAnchor.MiddleCenter, MenuUi.Parchment);
        MenuUi.Place(by.rectTransform, new Vector2(0f, 335f), new Vector2(1400f, 80f));
        Shade(by);
        Image byRule = MenuUi.MakeImage("Rule", header.transform, MenuUi.LineSprite, goldLine);
        MenuUi.Place(byRule.rectTransform, new Vector2(0f, 280f), new Vector2(760f, 14f));

        var groups = new CanvasGroup[team.Length];
        for (int i = 0; i < team.Length; i++)
        {
            float y = 140f - i * 210f;
            groups[i] = MakeGroup(root, "Member" + i);

            Text n = MenuUi.MakeText("Name", groups[i].transform, team[i].name.ToUpperInvariant(), 78, MenuUi.TitleFont, TextAnchor.MiddleCenter, gold);
            MenuUi.Place(n.rectTransform, new Vector2(0f, y), new Vector2(1400f, 110f));
            Shade(n);

            // the registration numbers (digits and slashes) are set in the game's body font so every glyph is sure to be there
            Text r = MenuUi.MakeText("Roll", groups[i].transform, team[i].roll, 36, MenuUi.BodyFont, TextAnchor.MiddleCenter, MenuUi.Parchment);
            MenuUi.Place(r.rectTransform, new Vector2(0f, y - 72f), new Vector2(1000f, 56f));
            Shade(r);
        }

        // ---- the sequence (unscaled time: the game may still be paused or slowed underneath)
        yield return Wait(1.2f);
        yield return Fade(title, 0f, 1f, 2.2f);
        yield return Wait(3.8f);
        yield return Fade(title, 1f, 0f, 1.4f);
        yield return Wait(0.8f);

        yield return Fade(header, 0f, 1f, 1.6f);
        yield return Wait(0.5f);
        for (int i = 0; i < groups.Length; i++)
        {
            yield return Fade(groups[i], 0f, 1f, 1.4f);
            yield return Wait(0.9f);
        }
        yield return Wait(3.5f);

        // everything out together
        for (float t = 0f; t < 2f; t += Time.unscaledDeltaTime)
        {
            float a = 1f - Ease(t / 2f);
            header.alpha = a;
            for (int i = 0; i < groups.Length; i++) groups[i].alpha = a;
            yield return null;
        }
        header.alpha = 0f;
        for (int i = 0; i < groups.Length; i++) groups[i].alpha = 0f;
        yield return Wait(1f);

        // already black, so the transition only needs a short fade-out; the credits canvas is dropped with the scene
        SceneTransition.Go(returnScene, 0.6f, 2.2f);
    }

    private static CanvasGroup MakeGroup(Transform parent, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(parent, false);
        MenuUi.Stretch(go.GetComponent<RectTransform>(), 0f);
        CanvasGroup g = go.GetComponent<CanvasGroup>();
        g.alpha = 0f;
        g.interactable = false;
        g.blocksRaycasts = false;
        return g;
    }

    private static void Shade(Text t)
    {
        Shadow s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.9f);
        s.effectDistance = new Vector2(3f, -3f);
    }

    private static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
    }

    private static IEnumerator Fade(CanvasGroup g, float from, float to, float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            g.alpha = Mathf.Lerp(from, to, Ease(t / seconds));
            yield return null;
        }
        g.alpha = to;
    }

    // Smootherstep, as in SceneTransition.
    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }
}
