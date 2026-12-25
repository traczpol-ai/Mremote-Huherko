using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace HuherkoRemote.Tests.Fuzzing;

/// <summary>Ways to damage a valid file or answer.</summary>
internal static class Damage
{
    private static readonly string LongText = new('A', 70_000);

    private static readonly string[] Values =
    [
        "", " ", "0", "1", "-1", "2147483647", "2147483648", "-2147483649", "99999999999999999999", "NaN", "1e400", "0,5",
        "true", "False", "null", "\"", "'", "<", ">", "&", "&amp;", "]]>", ";", ",", ":", "::", "@", "\\", "/", "..\\..\\x", "\t", "\r\n",
        "%", "%00", "%s", "{0}", "[::1]", "[", "://", "za\u017C\u00F3\u0142\u0107 \u6F22\u5B57 \U0001F511", "\uFFFD", "\u202E", LongText
    ];

    // XML cannot hold these, so they are only put into the text of a file.
    private static readonly string[] BrokenCharacters = ["\0", "\u0001", "\uD800", "\uDC00", "\uFFFF", "&#0;", "&#xD800;", "&#99999999;", "&x;", "\uFEFF"];

    public static string Value(Random random) => Values[random.Next(Values.Length)];

    /// <summary>Damages text of any kind.</summary>
    public static string Text(Random random, string valid)
    {
        switch (random.Next(20))
        {
            case 0: return "";
            case 1: return Noise(random, random.Next(1, 400));
            case 2: return WrongEncoding(random, valid);
            case 3: return Noise(random, 200_000);
        }

        string text = valid;
        for (int i = random.Next(1, 5); i > 0; i--) text = OneChange(random, text);
        return text;
    }

    /// <summary>Damages XML: half of the time the text, otherwise its elements, so that it stays well-formed.</summary>
    public static string Xml(Random random, string valid)
    {
        if (random.Next(2) == 0) return Text(random, valid);

        XmlDocument document = new() { XmlResolver = null };
        document.LoadXml(valid);
        for (int i = random.Next(1, 5); i > 0 && document.DocumentElement != null; i--) OneChange(random, document);
        try
        {
            return document.OuterXml;
        }
        catch (ArgumentException)
        {
            // Some of these documents, for example with a prefix without a namespace, cannot be written as XML.
            return Text(random, valid);
        }
    }

    public static byte[] Bytes(Random random, byte[] valid)
    {
        if (random.Next(20) == 0)
        {
            byte[] noise = new byte[random.Next(400)];
            random.NextBytes(noise);
            return noise;
        }

        byte[] bytes = valid.ToArray();
        if (random.Next(4) == 0) bytes = bytes[..random.Next(bytes.Length + 1)];
        for (int i = random.Next(1, 8); i > 0 && bytes.Length > 0; i--) bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
        return bytes;
    }

    /// <summary>Text of a few characters that mean something to many formats, and of any others.</summary>
    public static string Noise(Random random, int length)
    {
        const string special = "<>/=\"'&;:,.@[](){}%\\-+|#!? \t\r\n0123456789abcAZ";
        StringBuilder text = new(length);
        for (int i = 0; i < length; i++)
            text.Append(random.Next(10) == 0 ? (char)random.Next(0x10000) : special[random.Next(special.Length)]);
        return text.ToString();
    }

    private static string OneChange(Random random, string text)
    {
        int start = random.Next(text.Length + 1);
        int length = Math.Min(random.Next(random.Next(4) == 0 ? 2000 : 20), text.Length - start);
        string part = text.Substring(start, length);
        return random.Next(8) switch
        {
            0 => text[..start],
            1 => text[start..],
            2 => text.Remove(start, length),
            3 => text.Insert(start, part),
            4 => text.Insert(random.Next(text.Length + 1), part),
            5 => text.Remove(start, length).Insert(start, Value(random)),
            6 => text.Insert(start, BrokenCharacters[random.Next(BrokenCharacters.Length)]),
            _ => text.Remove(start, length).Insert(start, Noise(random, length))
        };
    }

    // As a file that says or is one encoding and is read as another.
    private static string WrongEncoding(Random random, string text)
    {
        Encoding[] encodings = [Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32, Encoding.Latin1];
        byte[] bytes = encodings[random.Next(encodings.Length)].GetBytes(text);
        if (random.Next(2) == 0) bytes = Bytes(random, bytes);
        using StreamReader reader = new(new MemoryStream(bytes), encodings[random.Next(encodings.Length)], detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static void OneChange(Random random, XmlDocument document)
    {
        XmlElement[] elements = document.GetElementsByTagName("*").OfType<XmlElement>().ToArray();
        XmlElement element = elements[random.Next(elements.Length)];
        XmlNode parent = element.ParentNode;
        switch (random.Next(8))
        {
            case 0 when parent is XmlElement:
                parent.RemoveChild(element);
                break;
            case 1 when parent is XmlElement:
                parent.InsertAfter(element.CloneNode(true), element);
                break;
            case 2 when parent is XmlElement:
                XmlElement target = elements[random.Next(elements.Length)];
                for (XmlNode node = target; node != null; node = node.ParentNode)
                    if (node == element) return;
                target.AppendChild(element);
                break;
            case 3 when element.Attributes.Count > 0:
                element.Attributes.RemoveAt(random.Next(element.Attributes.Count));
                break;
            case 4 when parent is XmlElement:
                XmlElement renamed = document.CreateElement("Other");
                foreach (XmlNode child in element.ChildNodes.OfType<XmlNode>().ToArray()) renamed.AppendChild(child);
                parent.ReplaceChild(renamed, element);
                break;
            case 5:
                element.AppendChild(document.CreateTextNode(Value(random)));
                break;
            case 6 when !element.ChildNodes.OfType<XmlElement>().Any():
                element.InnerText = Value(random);
                break;
            default:
                if (element.Attributes.Count > 0)
                    element.Attributes[random.Next(element.Attributes.Count)].Value = Value(random);
                break;
        }
    }
}
