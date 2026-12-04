// Offline validator for Project Alexander. Loaded by Check-Mod.ps1 through Add-Type, which
// compiles with the .NET Framework C# 5 compiler: no string interpolation, "?.", tuples or
// expression-bodied members.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PaModCheck
{
    /// <summary>One problem found in one file.</summary>
    public sealed class Finding
    {
        public string Severity;
        public string File;
        public int Line;
        public string Code;
        public string Message;
    }

    /// <summary>Severity labels; any Error makes Check-Mod.ps1 exit non-zero.</summary>
    public static class Severities
    {
        public const string Error = "ERROR";
        public const string Warning = "WARNING";
    }

    /// <summary>Options passed in from Check-Mod.ps1.</summary>
    public sealed class CheckOptions
    {
        public string ModRoot;
        public string[] VanillaRoots = new string[0];
        public string CacheFile;
        public bool UseCache = true;
        /// <summary>Paths, relative to the mod root, whose findings are reported. Null reports all.</summary>
        public string[] OnlyFiles;
    }

    /// <summary>Result of a check run.</summary>
    public sealed class CheckResult
    {
        public List<Finding> Findings = new List<Finding>();
        public int ModFilesScanned;
        public int VanillaFilesIndexed;
        public bool VanillaFromCache;
    }

    internal enum TokenKind { Word, Quoted, Operator }

    internal sealed class Token
    {
        public TokenKind Kind;
        public string Text;
        public int Line;
    }

    /// <summary>One "key op value" or "key = { ... }" statement, with the keys of its enclosing blocks.</summary>
    internal sealed class Statement
    {
        public Token Key;
        public Token Value;          // null for a block
        public bool IsBlock;
        public int Depth;
        public string Parent;        // key of the enclosing block, "" if anonymous, null at top level
    }

    /// <summary>Where a symbol is defined or used.</summary>
    internal sealed class Site
    {
        public string File;
        public int Line;
        public Site(string file, int line) { File = file; Line = line; }
    }

    /// <summary>Kinds of symbol the index tracks. The char is the tag used in the cache file.</summary>
    internal static class SymbolKind
    {
        public const char Definition = 'D';     // top-level database key (scripted effect, trigger, law, ...)
        public const char Modifier = 'M';       // static modifier
        public const char Variable = 'V';       // variable name that some script sets
        public const char Localization = 'L';   // English localization key
        public const char Event = 'E';          // event id
        public const char ScriptedGui = 'S';    // scripted GUI
        public const char Gfx = 'G';            // gfx file path, lowercase, relative to its in_game/main_menu/... root
        public static readonly char[] All = { Definition, Modifier, Variable, Localization, Event, ScriptedGui, Gfx };
    }

    /// <summary>All symbols defined by a set of files, per kind.</summary>
    internal sealed class SymbolIndex
    {
        private readonly Dictionary<char, HashSet<string>> sets = new Dictionary<char, HashSet<string>>();

        public SymbolIndex()
        {
            foreach (char kind in SymbolKind.All)
            {
                IEqualityComparer<string> comparer = kind == SymbolKind.Gfx
                    ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
                sets[kind] = new HashSet<string>(comparer);
            }
        }

        // Variable names built from scripted-effect parameters, such as "pa_ballot_$slot$_opt",
        // match any text in place of each parameter. Compiled on the first failed lookup.
        private const char ParameterMarker = '$';
        private const int MinimumParameterPrefix = 3;
        private readonly List<string> parameterizedVariables = new List<string>();
        private List<Regex> parameterizedVariablePatterns;

        public void Add(char kind, string name)
        {
            // A name like "$name$" with no fixed prefix would match everything, so it is not a pattern.
            if (sets[kind].Add(name) && kind == SymbolKind.Variable && name.IndexOf(ParameterMarker) >= MinimumParameterPrefix)
            {
                parameterizedVariables.Add(name);
                parameterizedVariablePatterns = null;
            }
        }

        public bool Contains(char kind, string name)
        {
            if (sets[kind].Contains(name)) return true;
            if (kind != SymbolKind.Variable || parameterizedVariables.Count == 0) return false;
            if (parameterizedVariablePatterns == null)
                parameterizedVariablePatterns = parameterizedVariables.Select(ToPattern).ToList();
            return parameterizedVariablePatterns.Any(pattern => pattern.IsMatch(name));
        }

        private static Regex ToPattern(string parameterizedName)
        {
            string pattern = "^" + Regex.Replace(parameterizedName, @"\$[^$]*\$|[^$]+",
                part => part.Value[0] == ParameterMarker ? "[A-Za-z0-9_]*" : Regex.Escape(part.Value)) + "$";
            return new Regex(pattern, RegexOptions.CultureInvariant);
        }
    }

    /// <summary>Splits Paradox script into tokens; reports strings that never close.</summary>
    internal static class Lexer
    {
        private const char ByteOrderMark = (char)0xFEFF;

        public static List<Token> Lex(string text, string file, List<Finding> findings)
        {
            var tokens = new List<Token>();
            int position = 0, line = 1, length = text.Length;
            while (position < length)
            {
                char current = text[position];
                if (current == '\n') { line++; position++; continue; }
                if (char.IsWhiteSpace(current) || current == ByteOrderMark) { position++; continue; }
                if (current == '#')
                {
                    while (position < length && text[position] != '\n') position++;
                    continue;
                }
                if (current == '"')
                {
                    int startLine = line;
                    var builder = new StringBuilder();
                    bool closed = false;
                    position++;
                    while (position < length)
                    {
                        char inner = text[position];
                        if (inner == '\\' && position + 1 < length)
                        {
                            builder.Append(inner).Append(text[position + 1]);
                            if (text[position + 1] == '\n') line++;
                            position += 2;
                            continue;
                        }
                        if (inner == '"') { closed = true; position++; break; }
                        if (inner == '\n') line++;
                        builder.Append(inner);
                        position++;
                    }
                    if (!closed && findings != null)
                        Checker.Report(findings, Severities.Error, file, startLine, "syntax", "Quoted string never closes.");
                    tokens.Add(new Token { Kind = TokenKind.Quoted, Text = builder.ToString(), Line = startLine });
                    continue;
                }
                if (current == '{' || current == '}')
                {
                    tokens.Add(new Token { Kind = TokenKind.Operator, Text = current.ToString(), Line = line });
                    position++;
                    continue;
                }
                if (current == '=' || current == '<' || current == '>' || current == '!' || current == '?')
                {
                    string op = current.ToString();
                    if (position + 1 < length && text[position + 1] == '=') { op += "="; position++; }
                    position++;
                    tokens.Add(new Token { Kind = TokenKind.Operator, Text = op, Line = line });
                    continue;
                }
                int start = position;
                while (position < length)
                {
                    char inner = text[position];
                    if (char.IsWhiteSpace(inner) || inner == '{' || inner == '}' || inner == '=' || inner == '<'
                        || inner == '>' || inner == '#' || inner == '"' || inner == '!' || inner == '?')
                        break;
                    position++;
                }
                tokens.Add(new Token { Kind = TokenKind.Word, Text = text.Substring(start, position - start), Line = line });
            }
            return tokens;
        }

        public static bool IsOpen(Token token) { return token.Kind == TokenKind.Operator && token.Text == "{"; }
        public static bool IsClose(Token token) { return token.Kind == TokenKind.Operator && token.Text == "}"; }
    }

    /// <summary>Turns tokens into statements and lone list values; checks that braces balance.</summary>
    internal static class Parser
    {
        public static void Walk(List<Token> tokens, string file, List<Finding> findings,
            Action<Statement> onStatement, Action<Token, string> onListValue)
        {
            var keys = new List<string>();
            var openLines = new List<int>();
            int index = 0, count = tokens.Count;
            while (index < count)
            {
                Token token = tokens[index];
                if (Lexer.IsClose(token))
                {
                    if (keys.Count == 0)
                    {
                        if (findings != null)
                            Checker.Report(findings, Severities.Error, file, token.Line, "syntax", "Unexpected '}' with no open block.");
                    }
                    else
                    {
                        keys.RemoveAt(keys.Count - 1);
                        openLines.RemoveAt(openLines.Count - 1);
                    }
                    index++;
                    continue;
                }
                if (Lexer.IsOpen(token))
                {
                    keys.Add("");
                    openLines.Add(token.Line);
                    index++;
                    continue;
                }
                Token next = index + 1 < count ? tokens[index + 1] : null;
                bool nextIsOperator = next != null && next.Kind == TokenKind.Operator && !Lexer.IsOpen(next) && !Lexer.IsClose(next);
                if (token.Kind != TokenKind.Operator && nextIsOperator && index + 2 < count)
                {
                    Token value = tokens[index + 2];
                    string parent = keys.Count == 0 ? null : keys[keys.Count - 1];
                    if (Lexer.IsOpen(value))
                    {
                        onStatement(new Statement { Key = token, IsBlock = true, Depth = keys.Count, Parent = parent });
                        keys.Add(token.Text);
                        openLines.Add(value.Line);
                        index += 3;
                        continue;
                    }
                    if (value.Kind != TokenKind.Operator)
                    {
                        onStatement(new Statement { Key = token, Value = value, Depth = keys.Count, Parent = parent });
                        // GUI form "name = widget_type { ... }": the block belongs to the key.
                        if (index + 3 < count && Lexer.IsOpen(tokens[index + 3]))
                        {
                            keys.Add(token.Text);
                            openLines.Add(tokens[index + 3].Line);
                            index += 4;
                            continue;
                        }
                        index += 3;
                        continue;
                    }
                    index += 2;
                    continue;
                }
                if (token.Kind != TokenKind.Operator && next != null && Lexer.IsOpen(next))
                {
                    // GUI form "template name { ... }" or "blockoverride "name" { ... }".
                    string parent = keys.Count == 0 ? null : keys[keys.Count - 1];
                    onStatement(new Statement { Key = token, IsBlock = true, Depth = keys.Count, Parent = parent });
                    keys.Add(token.Text);
                    openLines.Add(next.Line);
                    index += 2;
                    continue;
                }
                if (token.Kind != TokenKind.Operator)
                    onListValue(token, keys.Count == 0 ? null : keys[keys.Count - 1]);
                index++;
            }
            if (openLines.Count > 0 && findings != null)
            {
                Checker.Report(findings, Severities.Error, file, openLines[openLines.Count - 1], "syntax",
                    string.Format("'{{' is never closed ({0} unclosed at end of file; outermost opened at line {1}).",
                        openLines.Count, openLines[0]));
            }
        }
    }

    /// <summary>Runs every check over the mod, using vanilla files only as a source of definitions.</summary>
    public static class Checker
    {
        // Bump when extraction rules change so stale vanilla caches are rebuilt.
        private const string CacheFormatVersion = "pa-modcheck-7";
        // Cache layout: fingerprint line, then per game file an "F<tab>path<sep>root" line followed by
        // "<kind><tab>name" lines for the symbols that file defines.
        private const char CacheFileRecordTag = 'F';
        private const char CacheKeySeparator = '\u0001';
        private const string LocalizationLanguage = "english";
        private static readonly string[] GameSubRoots = { "in_game", "main_menu", "loading_screen" };
        private static readonly string[] ScriptExtensions = { ".txt", ".gui" };
        private static readonly string[] GfxExtensions = { ".dds", ".png", ".tga" };
        private static readonly HashSet<string> VariableSetters = new HashSet<string>(StringComparer.Ordinal)
        {
            "set_variable", "set_global_variable", "set_local_variable",
            "change_variable", "change_global_variable", "change_local_variable",
            "clamp_variable", "clamp_global_variable", "clamp_local_variable",
            "round_variable", "round_global_variable", "round_local_variable",
        };
        private static readonly HashSet<string> VariableCheckers = new HashSet<string>(StringComparer.Ordinal)
        {
            "has_variable", "has_global_variable", "has_local_variable",
        };
        // Keys whose plain-identifier value in a script file is a localization key.
        private static readonly HashSet<string> ScriptLocalizationKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "title", "desc", "custom_tooltip", "localization_key",
        };
        // Keys whose plain-identifier value in a .gui file is a localization key.
        private static readonly HashSet<string> GuiLocalizationKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "text", "tooltip",
        };
        // Folders whose nested keys are names of entries, never scripted effect or trigger calls.
        private static readonly HashSet<string> NestedDefinitionFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "coat_of_arms", "genes", "defines",
        };
        // The game shows a modifier by the localization key with this prefix plus its name.
        private const string StaticModifierNamePrefix = "STATIC_MODIFIER_NAME_";
        // Script-value operations whose "desc" is an optional breakdown label.
        private static readonly HashSet<string> ScriptValueMath = new HashSet<string>(StringComparer.Ordinal)
        {
            "add", "subtract", "multiply", "divide", "min", "max", "value", "modulo", "round_to", "fixed_range", "integer_range",
        };
        // Database folders where the same top-level key in several files is merged, not a clash.
        private static readonly HashSet<string> MergingFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "on_action", "defines", "named_colors", "trigger_localization", "effect_localization", "genes", "coat_of_arms",
        };

        private static readonly Regex Identifier = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);
        // A variable name as written where it is set; "$param$" parts are filled in by a scripted effect.
        private static readonly Regex VariableName = new Regex(@"^[A-Za-z_$][A-Za-z0-9_$]*$", RegexOptions.Compiled);
        private static readonly Regex LocalizationIdentifier = new Regex(@"^[A-Za-z_][A-Za-z0-9_.\-]*$", RegexOptions.Compiled);
        private static readonly Regex ModifierUser = new Regex(@"^(add|has|remove)_[a-z_]*modifier$", RegexOptions.Compiled);
        private static readonly Regex ModifierAdder = new Regex(@"^add_[a-z_]*modifier$", RegexOptions.Compiled);
        private static readonly Regex VariableRead = new Regex(@"(?<![A-Za-z0-9_])(?:global_|local_)?var:([A-Za-z_][A-Za-z0-9_]*)(?![A-Za-z0-9_$@\[])", RegexOptions.Compiled);
        private static readonly Regex LocalizationLoggingOff = new Regex(@"\blog_loc_errors\s*=\s*no\b", RegexOptions.Compiled);
        private static readonly Regex GuiVariableRead = new Regex(@"GetVariable\(\s*'([A-Za-z_][A-Za-z0-9_]*)'\s*\)", RegexOptions.Compiled);
        private static readonly Regex ScriptedGuiUse = new Regex(@"GetScriptedGui\(\s*'([A-Za-z_][A-Za-z0-9_]*)'\s*\)", RegexOptions.Compiled);
        private static readonly Regex GfxPath = new Regex(@"^gfx/.+\.(dds|png|tga)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex CommonFolder = new Regex(@"^[^/]+/common/([^/]+)/", RegexOptions.Compiled);
        private static readonly Regex LocalizationEntry = new Regex(@"^\s*([^\s:#""]+):(\d*)\s*(.*)$", RegexOptions.Compiled);
        private static readonly Regex LanguageHeader = new Regex(@"^l_([a-z_]+):\s*(#.*)?$", RegexOptions.Compiled);

        internal static void Report(List<Finding> findings, string severity, string file, int line, string code, string message)
        {
            findings.Add(new Finding { Severity = severity, File = file, Line = line, Code = code, Message = message });
        }

        /// <summary>Runs the whole check.</summary>
        public static CheckResult Run(CheckOptions options)
        {
            if (options == null || string.IsNullOrEmpty(options.ModRoot) || !Directory.Exists(options.ModRoot))
                throw new ArgumentException("Mod root folder does not exist.");

            var result = new CheckResult();
            string[] replacePaths = ReadReplacePaths(options.ModRoot);
            List<string> modFiles = ListGameFiles(options.ModRoot);
            var modRelativePaths = new HashSet<string>(modFiles.Select(path => Relative(options.ModRoot, path)), StringComparer.OrdinalIgnoreCase);

            var vanilla = LoadVanilla(options, modRelativePaths, replacePaths, result);
            var mod = new ModScan();
            foreach (string path in modFiles)
                mod.Scan(options.ModRoot, path);
            result.ModFilesScanned = mod.ScriptFileCount + mod.LocalizationFileCount;

            var findings = new List<Finding>(mod.Findings);
            ResolveUses(mod, vanilla, findings);
            ReportDuplicates(mod, findings);

            HashSet<string> only = options.OnlyFiles == null ? null
                : new HashSet<string>(options.OnlyFiles.Select(f => f.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase);
            result.Findings = findings
                .Where(f => only == null || only.Contains(f.File))
                .OrderBy(f => f.File, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Line)
                .ToList();
            return result;
        }

        private static void ResolveUses(ModScan mod, SymbolIndex vanilla, List<Finding> findings)
        {
            foreach (Use use in mod.Uses)
            {
                if (mod.Defined.Contains(use.Kind, use.Name) || vanilla.Contains(use.Kind, use.Name))
                    continue;
                Report(findings, use.Severity, use.Site.File, use.Site.Line, use.Code, use.Message);
            }
        }

        private static void ReportDuplicates(ModScan mod, List<Finding> findings)
        {
            foreach (var entry in mod.LocalizationSites.Where(e => e.Value.Count > 1))
            {
                Site first = entry.Value[0];
                foreach (Site other in entry.Value.Skip(1))
                {
                    Report(findings, Severities.Error, other.File, other.Line, "loc-duplicate", string.Format(
                        "Localization key '{0}' is already defined at {1}:{2}; one of them is ignored.", entry.Key, first.File, first.Line));
                }
            }
            foreach (var entry in mod.DefinitionSites.Where(e => e.Value.Count > 1))
            {
                Site first = entry.Value[0];
                string name = entry.Key.Substring(entry.Key.IndexOf('|') + 1);
                foreach (Site other in entry.Value.Skip(1))
                {
                    Report(findings, Severities.Warning, other.File, other.Line, "duplicate-definition", string.Format(
                        "'{0}' is also defined at {1}:{2}; only one of them takes effect.", name, first.File, first.Line));
                }
            }
        }

        // ----- vanilla index -----

        private static SymbolIndex LoadVanilla(CheckOptions options, HashSet<string> modRelativePaths,
            string[] replacePaths, CheckResult result)
        {
            var files = new List<VanillaFile>();
            foreach (string root in options.VanillaRoots.Where(Directory.Exists))
            {
                foreach (string path in ListGameFiles(root))
                    files.Add(new VanillaFile { Root = root, Path = path, Relative = Relative(root, path) });
            }
            result.VanillaFilesIndexed = files.Count;
            string fingerprint = Fingerprint(files);

            var perFile = new Dictionary<string, List<KeyValuePair<char, string>>>(StringComparer.OrdinalIgnoreCase);
            bool loaded = options.UseCache && TryReadCache(options.CacheFile, fingerprint, perFile);
            if (!loaded)
            {
                foreach (VanillaFile file in files)
                    perFile[file.Relative + CacheKeySeparator + file.Root] = ExtractVanilla(file);
                if (options.UseCache && !string.IsNullOrEmpty(options.CacheFile))
                    WriteCache(options.CacheFile, fingerprint, perFile);
            }
            result.VanillaFromCache = loaded;

            var index = new SymbolIndex();
            foreach (var entry in perFile)
            {
                string relative = entry.Key.Substring(0, entry.Key.IndexOf(CacheKeySeparator));
                bool overridden = modRelativePaths.Contains(relative) || IsReplaced(relative, replacePaths);
                foreach (var symbol in entry.Value)
                {
                    if (overridden && !SurvivesOverride(symbol.Key)) continue;
                    index.Add(symbol.Key, symbol.Value);
                }
            }
            return index;
        }

        // Images are looked up by path, and variable and localization names that vanilla uses are
        // kept even from overridden files: a mod copy of vanilla script still reads vanilla state,
        // and reporting every such read would bury the mod's own mistakes.
        private static bool SurvivesOverride(char kind)
        {
            return kind == SymbolKind.Gfx || kind == SymbolKind.Variable || kind == SymbolKind.Localization;
        }

        private sealed class VanillaFile
        {
            public string Root;
            public string Path;
            public string Relative;
        }

        private static List<KeyValuePair<char, string>> ExtractVanilla(VanillaFile file)
        {
            var symbols = new List<KeyValuePair<char, string>>();
            string extension = Path.GetExtension(file.Path).ToLowerInvariant();
            if (GfxExtensions.Contains(extension))
            {
                symbols.Add(new KeyValuePair<char, string>(SymbolKind.Gfx, StripSubRoot(file.Relative)));
                return symbols;
            }
            if (extension == ".gui") return symbols;
            var scan = new ModScan { CollectUses = false };
            scan.Scan(file.Root, file.Path);
            // Keep each symbol once: a file often reads the same variable many times.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in scan.Defined.Pairs())
            {
                if (seen.Add(pair.Key + pair.Value))
                    symbols.Add(pair);
            }
            return symbols;
        }

        private static string Fingerprint(List<VanillaFile> files)
        {
            long totalSize = 0, newest = 0;
            foreach (VanillaFile file in files)
            {
                var info = new FileInfo(file.Path);
                totalSize += info.Length;
                newest = Math.Max(newest, info.LastWriteTimeUtc.Ticks);
            }
            return string.Format("{0}|{1}|{2}|{3}", CacheFormatVersion, files.Count, totalSize, newest);
        }

        private static bool TryReadCache(string cacheFile, string fingerprint,
            Dictionary<string, List<KeyValuePair<char, string>>> perFile)
        {
            if (string.IsNullOrEmpty(cacheFile) || !File.Exists(cacheFile)) return false;
            using (var reader = new StreamReader(cacheFile, new UTF8Encoding(false)))
            {
                if (reader.ReadLine() != fingerprint) return false;
                List<KeyValuePair<char, string>> current = null;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length < 2) continue;
                    if (line[0] == CacheFileRecordTag)
                    {
                        current = new List<KeyValuePair<char, string>>();
                        perFile[line.Substring(2)] = current;
                    }
                    else if (current != null)
                    {
                        current.Add(new KeyValuePair<char, string>(line[0], line.Substring(2)));
                    }
                }
            }
            return true;
        }

        private static void WriteCache(string cacheFile, string fingerprint,
            Dictionary<string, List<KeyValuePair<char, string>>> perFile)
        {
            string folder = Path.GetDirectoryName(cacheFile);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            string temporary = cacheFile + ".tmp";
            using (var writer = new StreamWriter(temporary, false, new UTF8Encoding(false)))
            {
                writer.WriteLine(fingerprint);
                foreach (var entry in perFile)
                {
                    writer.Write(CacheFileRecordTag);
                    writer.Write('\t');
                    writer.WriteLine(entry.Key);
                    foreach (var symbol in entry.Value)
                    {
                        writer.Write(symbol.Key);
                        writer.Write('\t');
                        writer.WriteLine(symbol.Value);
                    }
                }
            }
            if (File.Exists(cacheFile)) File.Delete(cacheFile);
            File.Move(temporary, cacheFile);
        }

        // ----- file helpers -----

        private static List<string> ListGameFiles(string root)
        {
            var files = new List<string>();
            foreach (string subRoot in GameSubRoots)
            {
                string folder = Path.Combine(root, subRoot);
                if (!Directory.Exists(folder)) continue;
                foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    string extension = Path.GetExtension(path).ToLowerInvariant();
                    string relative = Relative(root, path);
                    if (IsScriptFile(relative, extension) || IsLocalizationFile(relative, extension) || GfxExtensions.Contains(extension))
                        files.Add(path);
                }
            }
            return files;
        }

        internal static bool IsScriptFile(string relative, string extension)
        {
            if (!ScriptExtensions.Contains(extension)) return false;
            string inner = StripSubRoot(relative);
            return extension == ".gui" || inner.StartsWith("common/", StringComparison.OrdinalIgnoreCase)
                || inner.StartsWith("events/", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsLocalizationFile(string relative, string extension)
        {
            if (extension != ".yml") return false;
            string inner = StripSubRoot(relative);
            return inner.StartsWith("localization/", StringComparison.OrdinalIgnoreCase)
                && (inner.IndexOf("/" + LocalizationLanguage + "/", StringComparison.OrdinalIgnoreCase) >= 0
                    || inner.EndsWith("_l_" + LocalizationLanguage + ".yml", StringComparison.OrdinalIgnoreCase));
        }

        internal static string Relative(string root, string path)
        {
            string fullRoot = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            return fullPath.Substring(fullRoot.Length).Replace('\\', '/');
        }

        internal static string StripSubRoot(string relative)
        {
            int slash = relative.IndexOf('/');
            return slash < 0 ? relative : relative.Substring(slash + 1);
        }

        private static bool IsReplaced(string relative, string[] replacePaths)
        {
            string inner = StripSubRoot(relative);
            return replacePaths.Any(replaced => inner.StartsWith(replaced + "/", StringComparison.OrdinalIgnoreCase));
        }

        private static string[] ReadReplacePaths(string modRoot)
        {
            string metadata = Path.Combine(modRoot, ".metadata", "metadata.json");
            if (!File.Exists(metadata)) return new string[0];
            string text = File.ReadAllText(metadata);
            Match block = Regex.Match(text, @"""replace_paths""\s*:\s*\[(.*?)\]", RegexOptions.Singleline);
            if (!block.Success) return new string[0];
            return Regex.Matches(block.Groups[1].Value, @"""([^""]+)""").Cast<Match>()
                .Select(m => m.Groups[1].Value.Replace('\\', '/').Trim('/')).ToArray();
        }

        // ----- per-file scan -----

        internal sealed class Use
        {
            public char Kind;
            public string Name;
            public Site Site;
            public string Severity;
            public string Code;
            public string Message;
        }

        internal sealed class DefinedSymbols
        {
            private readonly SymbolIndex index = new SymbolIndex();
            private readonly List<KeyValuePair<char, string>> pairs = new List<KeyValuePair<char, string>>();
            public void Add(char kind, string name) { index.Add(kind, name); pairs.Add(new KeyValuePair<char, string>(kind, name)); }
            public bool Contains(char kind, string name) { return index.Contains(kind, name); }
            public IEnumerable<KeyValuePair<char, string>> Pairs() { return pairs; }
        }

        /// <summary>Scans files, collecting definitions and, for mod files, uses and format problems.</summary>
        internal sealed class ModScan
        {
            public bool CollectUses = true;
            public readonly DefinedSymbols Defined = new DefinedSymbols();
            public readonly List<Use> Uses = new List<Use>();
            public readonly List<Finding> Findings = new List<Finding>();
            public readonly Dictionary<string, List<Site>> LocalizationSites = new Dictionary<string, List<Site>>(StringComparer.Ordinal);
            public readonly Dictionary<string, List<Site>> DefinitionSites = new Dictionary<string, List<Site>>(StringComparer.Ordinal);
            public int ScriptFileCount;
            public int LocalizationFileCount;

            public void Scan(string root, string path)
            {
                string relative = Relative(root, path);
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (GfxExtensions.Contains(extension))
                    Defined.Add(SymbolKind.Gfx, StripSubRoot(relative));
                else if (extension == ".yml")
                    ScanLocalization(relative, path);
                else
                    ScanScript(relative, path, extension);
            }

            private void AddUse(char kind, string name, string file, int line, string severity, string code, string message)
            {
                if (!CollectUses) return;
                Uses.Add(new Use { Kind = kind, Name = name, Site = new Site(file, line), Severity = severity, Code = code, Message = message });
            }

            private void ScanLocalization(string relative, string path)
            {
                LocalizationFileCount++;
                byte[] bytes = File.ReadAllBytes(path);
                bool hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                string text = new UTF8Encoding(false).GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
                string expectedSuffix = "_l_" + LocalizationLanguage + ".yml";
                if (CollectUses)
                {
                    if (!hasBom)
                        Report(Findings, Severities.Error, relative, 1, "loc-format", "File is not saved as UTF-8 with BOM; the game ignores it.");
                    if (!relative.EndsWith(expectedSuffix, StringComparison.OrdinalIgnoreCase))
                        Report(Findings, Severities.Error, relative, 1, "loc-format", "File name must end with '" + expectedSuffix + "'.");
                }

                string[] lines = text.Split('\n');
                bool headerSeen = false;
                for (int number = 1; number <= lines.Length; number++)
                {
                    string line = lines[number - 1].TrimEnd('\r');
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith("#")) continue;
                    if (!headerSeen)
                    {
                        headerSeen = true;
                        Match header = LanguageHeader.Match(trimmed);
                        if (CollectUses && (!header.Success || header.Groups[1].Value != LocalizationLanguage))
                            Report(Findings, Severities.Error, relative, number, "loc-format", "First line must be 'l_" + LocalizationLanguage + ":'.");
                        if (header.Success) continue;
                    }
                    Match entry = LocalizationEntry.Match(line);
                    if (!entry.Success)
                    {
                        if (CollectUses)
                            Report(Findings, Severities.Error, relative, number, "loc-format", "Line is not ' key: \"text\"' (check the colon).");
                        continue;
                    }
                    string key = entry.Groups[1].Value;
                    string value = entry.Groups[3].Value;
                    Defined.Add(SymbolKind.Localization, key);
                    if (!CollectUses) continue;

                    List<Site> sites;
                    if (!LocalizationSites.TryGetValue(key, out sites))
                        LocalizationSites[key] = sites = new List<Site>();
                    sites.Add(new Site(relative, number));

                    int lastQuote = value.LastIndexOf('"');
                    string afterLastQuote = lastQuote < 0 ? "" : value.Substring(lastQuote + 1).Trim();
                    if (!value.StartsWith("\"") || lastQuote <= 0 || (afterLastQuote.Length > 0 && !afterLastQuote.StartsWith("#")))
                        Report(Findings, Severities.Error, relative, number, "loc-format", "Value for '" + key + "' must be one quoted string on one line.");
                    foreach (Match read in GuiVariableRead.Matches(value))
                        AddVariableRead(read.Groups[1].Value, relative, number);
                    foreach (Match read in ScriptedGuiUse.Matches(value))
                        AddUse(SymbolKind.ScriptedGui, read.Groups[1].Value, relative, number, Severities.Error, "undefined-scripted-gui",
                            "Scripted GUI '" + read.Groups[1].Value + "' is not defined.");
                }
                if (CollectUses && !headerSeen)
                    Report(Findings, Severities.Error, relative, 1, "loc-format", "File is empty; it needs an 'l_" + LocalizationLanguage + ":' header.");
            }

            private void AddVariableRead(string name, string file, int line)
            {
                // Vanilla sets some variables from code or through dynamic names, so a variable the
                // game's own script reads is treated as known. Only the mod's own reads are checked.
                if (!CollectUses)
                {
                    Defined.Add(SymbolKind.Variable, name);
                    return;
                }
                AddUse(SymbolKind.Variable, name, file, line, Severities.Warning, "variable-never-set",
                    "Variable '" + name + "' is read but no script in the mod or game sets it.");
            }

            private void ScanScript(string relative, string path, string extension)
            {
                ScriptFileCount++;
                string text = File.ReadAllText(path);
                List<Finding> sink = CollectUses ? Findings : null;
                List<Token> tokens = Lexer.Lex(text, relative, sink);
                Match folderMatch = CommonFolder.Match(relative);
                string commonFolder = folderMatch.Success ? folderMatch.Groups[1].Value.ToLowerInvariant() : null;
                bool isEvents = StripSubRoot(relative).StartsWith("events/", StringComparison.OrdinalIgnoreCase);
                bool isGui = extension == ".gui";
                var context = new FileContext
                {
                    Relative = relative,
                    CommonFolder = commonFolder,
                    IsEvents = isEvents,
                    IsGui = isGui,
                    // Custom localization that opts out of the game's own missing-key logging
                    // (for example German grammar keys) is not checked either.
                    SkipLocalizationChecks = LocalizationLoggingOff.IsMatch(text),
                };

                Parser.Walk(tokens, relative, sink,
                    statement => OnStatement(statement, context),
                    (value, parent) => OnListValue(value, parent, context));

                foreach (Token token in tokens)
                {
                    if (token.Kind == TokenKind.Operator) continue;
                    if (!CollectUses)
                    {
                        // Game files: any variable vanilla mentions counts as known (see AddVariableRead).
                        foreach (Match read in VariableRead.Matches(token.Text))
                            AddVariableRead(read.Groups[1].Value, relative, token.Line);
                        continue;
                    }
                    foreach (Match read in VariableRead.Matches(token.Text))
                        AddVariableRead(read.Groups[1].Value, relative, token.Line);
                    foreach (Match read in GuiVariableRead.Matches(token.Text))
                        AddVariableRead(read.Groups[1].Value, relative, token.Line);
                    foreach (Match read in ScriptedGuiUse.Matches(token.Text))
                        AddUse(SymbolKind.ScriptedGui, read.Groups[1].Value, relative, token.Line, Severities.Error, "undefined-scripted-gui",
                            "Scripted GUI '" + read.Groups[1].Value + "' is not defined.");
                    if (GfxPath.IsMatch(token.Text))
                        AddUse(SymbolKind.Gfx, token.Text, relative, token.Line, Severities.Error, "missing-gfx",
                            "Image '" + token.Text + "' does not exist in the mod or the game.");
                }
            }

            private sealed class FileContext
            {
                public string Relative;
                public string CommonFolder;
                public bool IsEvents;
                public bool IsGui;
                public bool SkipLocalizationChecks;
                public bool IsDatabase { get { return CommonFolder != null || IsEvents; } }
            }

            private void OnStatement(Statement statement, FileContext context)
            {
                string key = statement.Key.Text;
                int line = statement.Key.Line;
                string value = statement.Value == null ? null : statement.Value.Text;
                bool plainValue = statement.Value != null && statement.Value.Kind != TokenKind.Operator;

                CollectDefinitions(statement, context, key, value, plainValue);
                if (!CollectUses) return;

                if (plainValue && Identifier.IsMatch(value)
                    && (ModifierUser.IsMatch(key) || (key == "modifier" && statement.Parent != null && ModifierAdder.IsMatch(statement.Parent))))
                {
                    AddUse(SymbolKind.Modifier, value, context.Relative, line, Severities.Error, "undefined-modifier",
                        "Modifier '" + value + "' is not defined in static_modifiers.");
                }

                if (context.IsDatabase && !context.IsGui && statement.Depth >= 1 && key.StartsWith("pa_", StringComparison.Ordinal)
                    && !IsNestedDefinition(statement, context)
                    && (statement.IsBlock || value == "yes" || value == "no"))
                {
                    AddUse(SymbolKind.Definition, key, context.Relative, line, Severities.Error, "undefined-script",
                        "'" + key + "' is used as a scripted effect or trigger but is not defined anywhere.");
                }

                if (plainValue && LocalizationIdentifier.IsMatch(value) && value != "yes" && value != "no" && IsLocalizationReference(statement, context, key))
                {
                    AddUse(SymbolKind.Localization, value, context.Relative, line, Severities.Warning, "missing-loc",
                        "Localization key '" + value + "' is not defined in the mod or game (" + LocalizationLanguage + ").");
                }

                if (plainValue && ((key == "id" && statement.Parent == "trigger_event") || (key == "trigger_event" && value.Contains("."))))
                {
                    AddUse(SymbolKind.Event, value, context.Relative, line, Severities.Error, "undefined-event",
                        "Event '" + value + "' is not defined.");
                }
            }

            private static bool IsLocalizationReference(Statement statement, FileContext context, string key)
            {
                if (context.SkipLocalizationChecks) return false;
                if (context.IsGui) return GuiLocalizationKeys.Contains(key);
                if (!context.IsDatabase || statement.Depth == 0) return false;
                // A "desc" inside script-value math labels a tooltip breakdown line, which may be unlocalized.
                if (key == "desc" && statement.Parent != null && ScriptValueMath.Contains(statement.Parent)) return false;
                if (ScriptLocalizationKeys.Contains(key)) return true;
                if (key == "name" && statement.Parent == "option") return true;
                return key == "text" && statement.Parent == "custom_tooltip";
            }

            // Second-level keys that define things rather than call them (policies inside a law).
            private static bool IsNestedDefinition(Statement statement, FileContext context)
            {
                if (context.CommonFolder != null && NestedDefinitionFolders.Contains(context.CommonFolder)) return true;
                return statement.Depth == 1 && context.CommonFolder == "laws";
            }

            private void CollectDefinitions(Statement statement, FileContext context, string key, string value, bool plainValue)
            {
                if (context.IsDatabase && !context.IsGui)
                {
                    if (statement.Depth == 0 && !key.StartsWith("@") && key != "namespace")
                    {
                        char kind = context.IsEvents ? SymbolKind.Event : SymbolKind.Definition;
                        Defined.Add(kind, key);
                        if (context.IsEvents) Defined.Add(SymbolKind.Definition, key);
                        if (context.CommonFolder == "static_modifiers")
                        {
                            Defined.Add(SymbolKind.Modifier, key);
                            AddUse(SymbolKind.Localization, StaticModifierNamePrefix + key, context.Relative, statement.Key.Line, Severities.Warning, "missing-loc",
                                "Modifier '" + key + "' has no '" + StaticModifierNamePrefix + key + "' localization; the game shows a placeholder name.");
                        }
                        if (context.CommonFolder == "scripted_guis") Defined.Add(SymbolKind.ScriptedGui, key);
                        if (CollectUses && statement.IsBlock && (context.IsEvents || !MergingFolders.Contains(context.CommonFolder)))
                        {
                            string siteKey = (context.IsEvents ? "events" : context.CommonFolder) + "|" + key;
                            List<Site> sites;
                            if (!DefinitionSites.TryGetValue(siteKey, out sites))
                                DefinitionSites[siteKey] = sites = new List<Site>();
                            sites.Add(new Site(context.Relative, statement.Key.Line));
                        }
                    }
                    else if (IsNestedDefinition(statement, context))
                    {
                        Defined.Add(SymbolKind.Definition, key);
                    }
                }

                if (plainValue) CollectVariable(statement, context, key, value);
            }

            private void CollectVariable(Statement statement, FileContext context, string key, string value)
            {
                if (!VariableName.IsMatch(value)) return;
                bool sets = VariableSetters.Contains(key)
                    || (key == "name" && statement.Parent != null && VariableSetters.Contains(statement.Parent));
                // In game files a removal also shows the name is real; the game may set it from code.
                bool vanillaRemoves = !CollectUses && key.StartsWith("remove_", StringComparison.Ordinal)
                    && key.EndsWith("variable", StringComparison.Ordinal);
                if (sets || vanillaRemoves)
                    Defined.Add(SymbolKind.Variable, value);
                else if (VariableCheckers.Contains(key) && Identifier.IsMatch(value))
                    AddVariableRead(value, context.Relative, statement.Key.Line);
            }

            private void OnListValue(Token value, string parent, FileContext context)
            {
                if (!CollectUses || context.IsGui) return;
                if (parent == "events" && value.Text.Contains(".") && !value.Text.Contains(":"))
                {
                    AddUse(SymbolKind.Event, value.Text, context.Relative, value.Line, Severities.Error, "undefined-event",
                        "Event '" + value.Text + "' is not defined.");
                }
            }
        }
    }

}
