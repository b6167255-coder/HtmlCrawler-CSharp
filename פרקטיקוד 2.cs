
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

// Single-file example implementation of the project described by the user.
// This file contains:
// - HtmlElement (tree node)
// - HtmlHelper (singleton; loads tag lists from JSON files or embedded defaults)
// - HtmlSerializer (loads URL and parses HTML into HtmlElement tree)
// - Selector (represents parsed CSS-like selector)
// - Extension methods for querying the tree
// - Small demo Main

namespace HtmlCrawlerExample
{

    #region HtmlElement
    public class HtmlElement
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Dictionary<string, string> Attributes { get; set; } = new();
        public List<string> Classes { get; set; } = new();
        public string InnerHtml { get; set; } = string.Empty;

        public HtmlElement Parent { get; set; }
        public List<HtmlElement> Children { get; set; } = new();

        public HtmlElement() { }
        public HtmlElement(string name)
        {
            Name = name;
        }

        // Descendants implemented with a Queue (BFS) and yield return
        public IEnumerable<HtmlElement> Descendants()
        {
            var q = new Queue<HtmlElement>();
            q.Enqueue(this);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                yield return cur;
                foreach (var c in cur.Children)
                    q.Enqueue(c);
            }
        }

        // Ancestors simple loop
        public IEnumerable<HtmlElement> Ancestors()
        {
            var cur = this.Parent;
            while (cur != null)
            {
                yield return cur;
                cur = cur.Parent;
            }
        }
    }
    #endregion

    #region HtmlHelper (Singleton)
    public sealed class HtmlHelper
    {
        private static readonly Lazy<HtmlHelper> _lazy = new(() => new HtmlHelper());
        public static HtmlHelper Instance => _lazy.Value;

        public string[] AllTags { get; private set; }
        public string[] SelfClosingTags { get; private set; }

        // Default embedded lists used if JSON files not found
        private readonly string[] _defaultAllTags = new[] { "html", "head", "body", "div", "span", "p", "a", "img", "br", "input", "meta", "link", "script", "style", "ul", "li", "ol", "table", "tr", "td", "th", "form", "label", "button", "h1", "h2", "h3", "h4", "h5", "h6" };
        private readonly string[] _defaultSelfClosing = new[] { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr" };

        private HtmlHelper()
        {
            try
            {
                // הגדרת נתיבי הקבצים מראש מונעת טעויות כתיב ומקלה על שינויים בעתיד
                string allTagsPath = "seed/HtmlTags.json";
                string voidTagsPath = "seed/HtmlVoidTags.json";

                if (File.Exists(allTagsPath))
                {
                    var t = File.ReadAllText(allTagsPath);
                    AllTags = JsonSerializer.Deserialize<string[]>(t) ?? _defaultAllTags;
                }
                else
                {
                    AllTags = _defaultAllTags;
                }

                if (File.Exists(voidTagsPath))
                {
                    var t = File.ReadAllText(voidTagsPath);
                    SelfClosingTags = JsonSerializer.Deserialize<string[]>(t) ?? _defaultSelfClosing;
                }
                else
                {
                    SelfClosingTags = _defaultSelfClosing;
                }
            }
            catch
            {
                // חזרה לברירות המחדל במקרה של שגיאת קריאה או פענוח
                AllTags = _defaultAllTags;
                SelfClosingTags = _defaultSelfClosing;
            }
        }

        public bool IsKnownTag(string name) => !string.IsNullOrEmpty(name) && AllTags.Contains(name.ToLower());
        public bool IsSelfClosing(string name) => !string.IsNullOrEmpty(name) && SelfClosingTags.Contains(name.ToLower());
    }
    #endregion

    #region HtmlSerializer (parsing)
    public class HtmlSerializer
    {
        private static readonly HttpClient _http = new();

        public async Task<string> Load(string url)
        {
            var response = await _http.GetAsync(url);
            response.EnsureSuccessStatusCode();
            var html = await response.Content.ReadAsStringAsync();
            return html;
        }

        // Main Parse function: returns root HtmlElement (html tag)
        public HtmlElement Parse(string html)
        {
            if (html == null) throw new ArgumentNullException(nameof(html));

            // Tokenize: tags and text nodes. Keep tags (including their <>), and text between tags.
            var tokenPattern = new Regex("(<[^>]+>)|([^<]+)", RegexOptions.Compiled);
            var matches = tokenPattern.Matches(html);

            var root = new HtmlElement("document"); // virtual root
            var current = root;
            var stack = new Stack<HtmlElement>();
            stack.Push(root);

            foreach (Match m in matches)
            {
                var tagToken = m.Groups[1].Value; // tag if not empty
                var textToken = m.Groups[2].Value; // text if not empty

                if (!string.IsNullOrWhiteSpace(tagToken))
                {
                    // Clean tag and analyze
                    var tag = tagToken.Trim();

                    // detect closing tag </name>
                    ///////////////////////////// var attributes = new Regex("([^\\s]*?)=\"(.*?)\"").Matches(htmlElement);

                    var closeMatch = Regex.Match(tag, "^<\\s*/\\s*([^\">\\s]+)\\s*> $", RegexOptions.IgnorePatternWhitespace | RegexOptions.Compiled);
                    if (closeMatch.Success)
                    {
                        var closingName = closeMatch.Groups[1].Value.ToLower();
                        // pop until we find matching opening tag (robustness)
                        while (stack.Count > 1)
                        {
                            var top = stack.Pop();
                            if (top.Name != null && top.Name.ToLower() == closingName)
                            {
                                current = stack.Peek();
                                break;
                            }
                        }
                        continue;
                    }

                    // opening or self-closing tag
                    // pattern: <name ...attrs... /> or <name ...attrs...>
                    var openMatch = Regex.Match(tag, "^<\\s*([^\\s>/]+)([^>]*)>$", RegexOptions.Compiled);
                    if (!openMatch.Success) continue; // skip malformed

                    var tagName = openMatch.Groups[1].Value;
                    var rest = openMatch.Groups[2].Value; // attributes + maybe trailing /

                    var isExplicitSelfClosing = tag.EndsWith("/>");
                    var helper = HtmlHelper.Instance;
                    var isImplicitSelfClosing = helper.IsSelfClosing(tagName);
                    var isSelfClosing = isExplicitSelfClosing || isImplicitSelfClosing;

                    var element = new HtmlElement(tagName);

                    // parse attributes from rest
                    var attrPattern = new Regex("([\\w:-]+)(?:\\s*=\\s*(\"([^\"]*)\"|'([^']*)'|([^\\s\"'>]+)))?", RegexOptions.Compiled);
                    var attrMatches = attrPattern.Matches(rest);
                    foreach (Match am in attrMatches)
                    {
                        var aName = am.Groups[1].Value;
                        var aVal = am.Groups[3].Success ? am.Groups[3].Value : (am.Groups[4].Success ? am.Groups[4].Value : (am.Groups[5].Success ? am.Groups[5].Value : string.Empty));
                        element.Attributes[aName] = aVal;
                        if (aName.ToLower() == "id") element.Id = aVal;
                        if (aName.ToLower() == "class")
                        {
                            var classes = aVal.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            element.Classes.AddRange(classes);
                        }
                    }

                    // attach to tree
                    element.Parent = current;
                    current.Children.Add(element);

                    if (!isSelfClosing)
                    {
                        // descend into new element
                        stack.Push(element);
                        current = element;
                    }
                    // else: stay at current
                }
                else if (!string.IsNullOrWhiteSpace(textToken))
                {
                    // text node -> set InnerHtml of current (append)
                    var txt = textToken.Trim();
                    if (!string.IsNullOrEmpty(txt))
                    {
                        // If current already has InnerHtml, append with a space
                        if (string.IsNullOrEmpty(current.InnerHtml)) current.InnerHtml = txt;
                        else current.InnerHtml += " " + txt;
                    }
                }
            }

            return root;
        }
    }
    #endregion

    #region Selector and parsing
    public class Selector
    {
        public string TagName { get; set; }
        public string Id { get; set; }
        public List<string> Classes { get; set; } = new();

        public Selector Parent { get; set; }
        public Selector Child { get; set; }

        // Parse a full selector like: div#myid.class1.class2 span.other
        public static Selector Parse(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;

            var parts = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var root = new Selector();
            var current = root;

            foreach (var part in parts)
            {
                // parse part into tag/id/classes (split by # and . but keep order)
                var s = part.Trim();
                var tag = (string)null;
                var id = (string)null;
                var classes = new List<string>();

                var buffer = "";
                char mode = 't'; // t=tag or start
                for (int i = 0; i < s.Length; i++)
                {
                    var c = s[i];
                    if (c == '#')
                    {
                        if (mode == 't' && buffer.Length > 0) { tag = buffer; buffer = ""; }
                        mode = 'i';
                        continue;
                    }
                    if (c == '.')
                    {
                        if (mode == 't' && buffer.Length > 0) { tag = buffer; buffer = ""; }
                        if (mode == 'i' && buffer.Length > 0) { id = buffer; buffer = ""; }
                        mode = 'c';
                        continue;
                    }
                    buffer += c;
                }
                if (mode == 't' && buffer.Length > 0) tag = buffer;
                else if (mode == 'i' && buffer.Length > 0) id = buffer;
                else if (mode == 'c' && buffer.Length > 0) classes.Add(buffer);

                // If there were multiple classes (e.g. multiple . parts), we need to re-parse using regex for dot tokens
                if (s.Contains('.'))
                {
                    var dotParts = Regex.Split(s, "\\.").Where(x => !string.IsNullOrEmpty(x)).ToArray();
                    // first dotPart might include tag and id, so parse that piece for a tag and id
                    if (dotParts.Length > 0)
                    {
                        var first = dotParts[0];
                        // if first contains '#'
                        if (first.Contains('#'))
                        {
                            var split = first.Split('#');
                            if (!string.IsNullOrEmpty(split[0]) && HtmlHelper.Instance.IsKnownTag(split[0])) tag = split[0];
                            if (split.Length > 1) id = split[1];
                        }
                        else
                        {
                            if (HtmlHelper.Instance.IsKnownTag(first)) tag = first;
                        }
                        // remaining dotParts are pure classes
                        for (int k = 1; k < dotParts.Length; k++) if (!string.IsNullOrEmpty(dotParts[k])) classes.Add(dotParts[k]);
                    }
                }
                // If there was a # and remaining classes after it
                if (s.Contains('#') && s.Contains('.'))
                {
                    // already handled above in dot branch
                }

                // If tag is still null but the segment has no '#' or '.' and is a known tag, set it
                if (tag == null && !s.Contains('#') && !s.Contains('.') && HtmlHelper.Instance.IsKnownTag(s)) tag = s;

                // assign to current selector
                current.TagName = tag;
                current.Id = id;
                current.Classes = classes;

                // prepare next level if there are more parts
                if (parts.Last() != part)
                {
                    var next = new Selector { Parent = current };
                    current.Child = next;
                    current = next;
                }
            }

            return root;
        }
    }
    #endregion

    #region Query Extensions
    public static class HtmlQueryExtensions
    {
        // matches single element against a single selector node
        public static bool Matches(this HtmlElement el, Selector s)
        {
            if (s == null) return true; // no constraints
            if (!string.IsNullOrEmpty(s.TagName) && !string.Equals(el.Name, s.TagName, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(s.Id) && !string.Equals(el.Id, s.Id, StringComparison.Ordinal)) return false;
            if (s.Classes != null && s.Classes.Count > 0)
            {
                foreach (var c in s.Classes)
                {
                    if (!el.Classes.Any(x => string.Equals(x, c, StringComparison.Ordinal))) return false;
                }
            }
            return true;
        }

        // public entry: query by selector string
        public static List<HtmlElement> Query(this HtmlElement root, string selectorString)
        {
            var selector = Selector.Parse(selectorString);
            var results = new List<HtmlElement>();
            var seen = new HashSet<HtmlElement>();
            if (selector == null) return results;

            // Start recursion from root
            QueryRecursive(root, selector, results, seen);
            return results;
        }

        private static void QueryRecursive(HtmlElement root, Selector selector, List<HtmlElement> results, HashSet<HtmlElement> seen)
        {
            // הסרנו את ה-ToList() כדי לשמור על IEnumerable עצל (Lazy Evaluation).
            // החיפוש יתבצע רק מתי שבאמת נצטרך לעבור על האיברים.
            var candidates = root.Descendants().Where(el => el.Matches(selector));

            if (selector.Child == null)
            {
                // הגענו לסלקטור האחרון בשרשרת
                foreach (var c in candidates)
                {
                    // HashSet.Add מחזיר שקר אם האיבר כבר קיים שם, כך אנו חוסכים את קריאת ה-Contains
                    if (seen.Add(c))
                    {
                        results.Add(c);
                    }
                }
            }
            else
            {
                // יש עוד סלקטורים בשרשרת, נמשיך ברקורסיה
                foreach (var c in candidates)
                {
                    QueryRecursive(c, selector.Child, results, seen);
                }
            }
        }
    }
    #endregion

    #region Demo
    public static class Demo
    {
        // Simple demo showing how to use the components. Replace URL or use sample HTML.
        public static async Task RunDemo()
        {
            var serializer = new HtmlSerializer();

            // Example 1: parse local HTML string
            //var sample = "<html><body><div id=\"container\"><div class=\"card\"><p class=\"text\">Hello</p></div></div></body></html>";
            //var root = serializer.Parse(sample);

            //var found = root.Query("div#container .text");

            // Example 2: load from URL (uncomment to use)
            var html = await serializer.Load("https://example.com");
            var rootFromSite = serializer.Parse(html);
            var links = rootFromSite.Query("a");
            Console.WriteLine($"Found {links.Count} elements for selector 'div#container .text'");

            // Print first found element inner text
            if (links.Count > 0)
                Console.WriteLine(links[0].InnerHtml);
        }

        public static async Task Main(string[] args)
        {
            await RunDemo();
        }
    }
    #endregion

}
