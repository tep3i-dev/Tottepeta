namespace Tottepeta.Core.Localization;

/// <summary>知らせの文の組み立て。</summary>
public static class MessageText
{
    /// <summary>
    /// 最初の改行か文の切れ目までを見出しに（末尾の句点は外す）、残りを本文にする。
    /// 文の切れ目は「。」と、英文の「. 」。後ろに空白のないピリオド（版の番号・拡張子・パス）と、
    /// かっこの中のピリオド（文に差し込んだパス）では切らない。
    /// </summary>
    public static (string Heading, string Body) SplitHeading(string message)
    {
        string text = message.Trim();
        int cut = FirstBreak(text);
        string heading = text[..cut].Trim().TrimEnd('。', '.');
        string body = text[cut..].Trim();
        return (heading, body);
    }

    private static int FirstBreak(string text)
    {
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '\n':
                    return i;
                case '。':
                    return i + 1;
                case '(' or '（':
                    depth++;
                    break;
                case ')' or '）':
                    depth--;
                    break;
                case '.' when depth <= 0 && i + 1 < text.Length && text[i + 1] == ' ':
                    return i + 1;
            }
        }
        return text.Length;
    }
}
