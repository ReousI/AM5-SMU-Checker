using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Security.Cryptography;

using SharpCompress.Archives;
using SharpCompress.Compressors.LZMA;





namespace AM5SMU
{
    class Program
    {

        class SmuResult
        {
            public string Family { get; set; } = "";
            public string Version { get; set; } = "";
            public int Length { get; set; }
            public int Offset { get; set; }
        }

        static readonly string[] zipFileBlacklist =
        {
            "/",
            ".txt",
            ".ini",
            ".bat",
            ".exe"
        };

        static void Main(string[] args)
        {
            Console.Title = "AM5 SMU Checker v1.18";

            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

            if (args.Length == 0)
            {
                return;
            }

            foreach (var arg in args)
            {
                bool isArchive =
                    arg.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                    arg.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) ||
                    arg.EndsWith(".rar", StringComparison.OrdinalIgnoreCase);

                if (!File.Exists(arg))
                {
                    continue;
                }

                if (OperatingSystem.IsWindows())
                {
                    try
                    {
                        int w = Math.Min(76, Console.LargestWindowWidth);
                        int h = Math.Min(42, Console.LargestWindowHeight);
                        if (w > 0 && h > 0) Console.SetWindowSize(w, h);
                    }
                    catch { }
                }

                Console.BackgroundColor = ConsoleColor.DarkBlue;
                Log("                            U E F I   I N F O                              ", ConsoleColor.White);
                Console.ResetColor();

                string? biosName = null;
                byte[]? biosBytes = null;

                bool useSha256 = false;
                bool useChecksum16 = false;
                string? archiveChecksum = null;
                string? biosChecksum = null;


                string ext = Path.GetExtension(arg).ToLowerInvariant();

                if (ext == ".zip" || ext == ".7z" || ext == ".rar")
                {
                    using var archive = ArchiveFactory.Open(arg);

                    var entry = archive.Entries
                        .Where(e => !e.IsDirectory)
                        .Where(e => !string.IsNullOrEmpty(e.Key))
                        .Where(e => !zipFileBlacklist.Any(x =>
                            e.Key?.EndsWith(x, StringComparison.OrdinalIgnoreCase) == true))
                        .OrderByDescending(e => e.Size)
                        .FirstOrDefault();

                    if (entry != null)
                    {
                        biosName = Path.GetFileName(entry.Key);
                        using var entryStream = entry.OpenEntryStream();

                        biosBytes = new byte[entry.Size];

                        int totalRead = 0;

                        while (totalRead < biosBytes.Length)
                        {
                            int read = entryStream.Read(
                                biosBytes,
                                totalRead,
                                biosBytes.Length - totalRead);

                            if (read <= 0)
                                break;
                            totalRead += read;
                        }
                    }


                    if (biosName is null || biosBytes is null)
                    {
                        Log($"Could not retrieve bios from {arg}\n", ConsoleColor.DarkRed);
                        continue;
                    }
                }
                else
                {
                    biosName = Path.GetFileName(arg);
                    biosBytes = File.ReadAllBytes(arg);
                }



                // ##########################   Agesa, Name, Version    ###################################################### 
                CombinedResult? both = null;
                try
                {
                    both = AgesaLzmaScanner.TryFindAgesaAndAmiInLzma(biosBytes);
                    if (both != null)
                    {
                        string oem = (both.NameWords != null && both.NameWords.Length > 0) ? both.NameWords[0] : string.Empty;
                        {
                            bool isGigabyte = oem.Contains("Gigabyte", StringComparison.OrdinalIgnoreCase);
                            bool isShaBoard = oem.Contains("ASRock", StringComparison.OrdinalIgnoreCase) ||
                                              oem.Contains("ASUSTeK", StringComparison.OrdinalIgnoreCase) ||
                                              oem.Contains("Micro-Star", StringComparison.OrdinalIgnoreCase) ||
                                              oem.Contains("Sapphire", StringComparison.OrdinalIgnoreCase);

                            useSha256 = isArchive && isShaBoard;
                            useChecksum16 = !isArchive && isGigabyte;

                            if (useSha256)
                            {
                                using (var fs = File.OpenRead(arg))
                                using (var sha = SHA256.Create())
                                {
                                    archiveChecksum = Convert.ToHexString(sha.ComputeHash(fs));
                                    biosChecksum = ComputeSHA256(biosBytes);
                                }
                            }
                            else if (useChecksum16)
                            {
                                using (var fs = File.OpenRead(arg))
                                {
                                    archiveChecksum = ComputeChecksum16(fs).ToString("X4");
                                    biosChecksum = ComputeChecksum16(biosBytes).ToString("X4");
                                }
                            }
                        }


                        string board = (both.NameWords != null && both.NameWords.Length > 1) ? both.NameWords[1] : string.Empty;
                        bool agesaFound = !string.IsNullOrEmpty(both.Agesa);
                        string agesa = $"AGESA {both.Agesa}";
                        int customWidth = 75;
                        int padoem = Math.Max(0, (customWidth - oem.Length) / 2);
                        int padBoard = Math.Max(0, (customWidth - board.Length) / 2);
                        int padAgesa = Math.Max(0, (customWidth - agesa.Length) / 2);
                        Log(new string(' ', padoem) + oem);
                        Log(new string(' ', padBoard) + board, ConsoleColor.DarkYellow);
                        if (agesaFound)
                        {
                            Log(new string(' ', padAgesa) + agesa, ConsoleColor.White);
                        }

                        Log("───────────────────────────────────────────────────────────────────────────", ConsoleColor.DarkGray);
                        Console.ResetColor();

                        string buildDate = ReformatAmiDateToDMY(both.AmiLastWord2);
                        if (!string.IsNullOrEmpty(buildDate) && buildDate.Contains("2012"))
                        {
                            buildDate = "N/A";
                        }
                        if (!string.IsNullOrEmpty(both.AmiLastWord1))
                            {
                            if (both.NameWords != null && both.NameWords.Length > 0)

                            {
                                var firstName = both.NameWords[0];
                                if (firstName.IndexOf("ASRock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    firstName.IndexOf("NZXT", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    var ver = ExtractVersionFromFileName(biosName);
                                    both.AmiLastWord1 = !string.IsNullOrEmpty(ver) ? ver : "N/A";
                                }
                            }
                            bool isAsus =
                            oem.Contains("ASUSTeK", StringComparison.OrdinalIgnoreCase);

                            if (isAsus && (!string.IsNullOrEmpty(both.MbecVersion) || !string.IsNullOrEmpty(both.LedVersion)))
                            {
                                //Log("   UEFI Version    EC Version    Build Date     LED EC FW     File Size", ConsoleColor.Gray);
                                //Log($"  {CenterText(both.AmiLastWord1, 14)}   {both?.MbecVersion.PadRight(13)} {buildDate.PadRight(14)} {both?.LedVersion.PadRight(13)} {BytesToKB(biosBytes.Length).ToString("#,0", Punkt)} KB");
                                Log("     Build Date    EC Version   UEFI Version    LED EC FW    File Size", ConsoleColor.Gray);
                                Log($"     {buildDate.PadRight(13)} {both?.MbecVersion.PadRight(13)}{CenterText(both.AmiLastWord1, 12)} {both?.LedVersion.PadLeft(12)} {BytesToKB(biosBytes.Length).ToString("#,0", Punkt).PadLeft(9)} KB");
                            }
                            else
                            { 
                                //Log("        UEFI Version            Build Date              File Size", ConsoleColor.Gray);
                                //Log($"        {both.AmiLastWord1.PadRight(21)}   {buildDate.PadRight(21)}   {BytesToKB(biosBytes.Length).ToString("#,0", Punkt)} KB");
                                Log("        Build Date              UEFI Version             File Size", ConsoleColor.Gray);
                                Log($"        {buildDate.PadRight(24)}{CenterText(both.AmiLastWord1, 12)} {BytesToKB(biosBytes.Length).ToString("#,0", Punkt).PadLeft(18)} KB");
                            }
                            Console.ResetColor();
                        }
                    }
                }
                catch
                { }



                // Chipsatz  +++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++
                var oChipx = SearchPattern(biosBytes, "5F 50 54 5F", 0x0);
                if (oChipx.Any())
                {
                    Log("───────────────────────────────────────────────────────────────────────────", ConsoleColor.DarkGray);
                    int foundCount = 0;
                    foreach (var smuOffset in oChipx)
                    {
                        if (smuOffset - 0x94 < 0 || smuOffset + 0x98 > biosBytes.Length)
                            continue;

                        var span = biosBytes.AsSpan(smuOffset);
                        int smuLen = BitConverter.ToInt32(biosBytes, smuOffset - 0x94);

                        string date = $"{span[0x8E]:X2}.{span[0x8D]:X2}.20{span[0x8C]:X2}";                
                        string smuVer = $"{span[0x8F]:X2}.{span[0x90]:X2}.{span[0x91]:X2}"; 
                        string fw = "FW" + Encoding.ASCII.GetString(biosBytes, smuOffset + 0x93, 5); 

                        Log($"        Chipset Info:   {smuVer} | {fw} | {date} | ({BytesToKB(smuLen):N0} KB)", ConsoleColor.Gray);

                        foundCount++;
                        if (foundCount >= 2)
                            break;
                    }
                }



                Console.Write(Environment.NewLine);
                Console.BackgroundColor = ConsoleColor.DarkBlue;
                Log("        S Y S T E M    M A N A G E M E N T    U N I T    [ S M U ]         ", ConsoleColor.White);
                Console.BackgroundColor = ConsoleColor.DarkCyan;
                Log("    Version        Size        CPU/APU  Family               Offset        ", ConsoleColor.Black);
                Console.ResetColor();


                var smuHits = SearchPattern(biosBytes, "24 50 53 31");
                HashSet<int> printedOffsets = new();
                List<SmuResult> results = new();

                foreach (var hit in smuHits)
                {
                    int smuOffset = hit - 0x10;
                    if (smuOffset < 0 || smuOffset + 0x80 >= biosBytes.Length)
                        continue;
                    if (!printedOffsets.Add(smuOffset))
                        continue;

                    byte cpuId = biosBytes[smuOffset + 0x62];
                    string family = cpuId switch
                    {
                        0x54 => "Raphael/X      7xx0 CPU",
                        0x4C => "Phoenix/2      8xx0 APU",
                        0x62 => "Granite Ridge  9xx0 CPU",
                        0x65 => "Krackan/2    AI xxx APU",
                        //0x00 => "Zen6     xxxx CPU",
                        _ => string.Empty};

                    if (string.IsNullOrEmpty(family))
                        continue;

                    int smuLen = cpuId switch
                    {
                        0x65 => BitConverter.ToInt32(biosBytes, smuOffset + 0x14) + 0x800,
                        _ => BitConverter.ToInt32(biosBytes, smuOffset + 0x6C)
                    };
                    if (smuLen < 50 * 1024)
                        continue;

                    if (cpuId is 0x54 or 0x62 && biosBytes[smuOffset + 0x7C] != 0x08)
                        continue;
                    
                    if ((biosBytes[smuOffset + 0x38], biosBytes[smuOffset + 0x39]) is not
                        ((0xD6, 0x3D) or (0xB1, 0xFF)))
                        continue;
                    

                    string smuVer = (biosBytes[smuOffset + 0x63] > 0 ? $"{biosBytes[smuOffset + 0x63]}." : "") +
                        $"{biosBytes[smuOffset + 0x62]:00}." +
                        $"{biosBytes[smuOffset + 0x61]:00}." +
                        $"{biosBytes[smuOffset + 0x60]}";

                    results.Add(new SmuResult {Family = family, Version = smuVer, Length = smuLen, Offset = smuOffset});
                }

                string[] familyOrder = {"Raphael/X      7xx0 CPU",
                                        "Phoenix/2      8xx0 APU",
                                        "Granite Ridge  9xx0 CPU",
                                        "Krackan/2    AI xxx APU"
                                       };

                bool firstGroup = true;

                foreach (var family in familyOrder)
                {
                    if (!firstGroup)
                    {
                        Log(
                            "   ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─",
                            ConsoleColor.DarkGray);
                    }

                    firstGroup = false;

                    var familyResults = results
                        .Where(x => x.Family == family)
                        .Take(2)
                        .ToList();

                    if (familyResults.Any())
                    {
                        foreach (var r in familyResults)
                        {
                            Log(
                                $"   {r.Version.PadRight(11)}   " +
                                $"({BytesToKB(r.Length).ToString("N0").PadLeft(3)} KB) " +
                                $"  {r.Family}   " +
                                $"[{r.Offset:X8}-{(r.Offset + r.Length):X8}]",
                                ConsoleColor.Green);
                        }
                        continue;
                    }
                    if (family == "Raphael/X      7xx0 CPU")
                    {
                        byte[] rpl1 = { 0x12, 0x60, 0x0A, 0x05, 0x80 };
                        byte[] mask1 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        byte[] rpl2 = { 0x13, 0x60, 0x0A, 0x05, 0x80 };
                        byte[] mask2 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        if (ContainsSequenceMasked(biosBytes, rpl1, mask1) || ContainsSequenceMasked(biosBytes, rpl2, mask2))

                        {
                            Log("   Found Raphael CPUID but SMU detection failed\n   Program update may be necessary", ConsoleColor.DarkGray);
                        }
                        else
                        {
                            Log("   Could't find any Raphael SMU or CPUID - CPU may not be supported", ConsoleColor.DarkGray);
                        }
                    }
                    else if (family == "Phoenix/2      8xx0 APU")
                    {
                        byte[] phx1 = { 0x52, 0x70, 0x0A, 0x05, 0x80 };
                        byte[] mask1 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        byte[] phx2 = { 0x80, 0x70, 0x0A, 0x05, 0x80 };
                        byte[] mask2 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        if (ContainsSequenceMasked(biosBytes, phx1, mask1) || ContainsSequenceMasked(biosBytes, phx2, mask2))
                        {
                            Log("   Found Phoenix CPUID but SMU detection failed\n   Program update may be necessary", ConsoleColor.DarkGray);
                        }
                        else
                        {
                            Log("   Could't find any Phoenix SMU or CPUID - APU may not be supported", ConsoleColor.DarkGray);
                        }
                    }
                    else if (family == "Granite Ridge  9xx0 CPU")
                    {
                        byte[] gnr1 = { 0x40, 0x40, 0x0B, 0x15, 0x80 };
                        byte[] mask1 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        byte[] gnr2 = { 0x41, 0x40, 0x0B, 0x15, 0x80 };
                        byte[] mask2 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        if (ContainsSequenceMasked(biosBytes, gnr1, mask1) || ContainsSequenceMasked(biosBytes, gnr2, mask2))

                        {
                            Log("   Found Granite Ridge CPUID but SMU detection failed\n   Program update may be necessary", ConsoleColor.DarkGray);
                        }
                        else
                        {
                            Log("   Could't find any Granite Ridge SMU or CPUID - CPU may not be supported", ConsoleColor.DarkGray);
                        }
                    }
                    else if (family == "Krackan/2    AI xxx APU")
                    {
                        byte[] krk1 = { 0x80, 0x60, 0x0B, 0x16, 0x80 };
                        byte[] mask1 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        byte[] krk2 = { 0x00, 0x60, 0x0B, 0x15, 0x80 };
                        byte[] mask2 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };

                        if (ContainsSequenceMasked(biosBytes, krk1, mask1) || ContainsSequenceMasked(biosBytes, krk2, mask2))
                        {
                            Log("   Found Krackan CPUID but SMU detection failed\n   Program update may be necessary", ConsoleColor.DarkGray);
                        }
                        else
                        {
                            Log("   Could't find any Krackan SMU or CPUID - APU may not be supported", ConsoleColor.DarkGray);
                        }
                    }
                }







                // Strix Point 00B20F
                {
                    const int CHECK_OFFSET = 0x320;

                    byte[] stxp = { 0x00, 0x20, 0x0B, 0x15, 0x80 };
                    byte[] mask2 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };
                    byte[] prefix = { 0x00, 0x20, 0x0B };

                    int first = FindSequenceMasked(biosBytes, stxp, mask2);
                    if (first != -1 && MatchPrefixAt(biosBytes, first + CHECK_OFFSET, prefix))
                    {
                        Log("   ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─", ConsoleColor.DarkGray);
                        Log("   Found Strix Point CPUID but SMU detection failed\n   Program update may be necessary", ConsoleColor.DarkGray);
                    }
                }
                // Gorgon Point 00B30F
                {
                    const int CHECK_OFFSET = 0x320;

                    byte[] grgp1 = { 0x00, 0x30, 0x0B, 0x15, 0x80 };
                    byte[] mask1 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };
                    byte[] prefix1 = { 0x00, 0x30, 0x0B };

                    byte[] grgp2 = { 0x80, 0x30, 0x0B, 0x15, 0x80 };
                    byte[] mask2 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };
                    byte[] prefix2 = { 0x80, 0x30, 0x0B };

                    bool shouldLog = false;

                    int i1 = FindSequenceMasked(biosBytes, grgp1, mask1);
                    if (i1 != -1 && MatchPrefixAt(biosBytes, i1 + CHECK_OFFSET, prefix1))
                        shouldLog = true;

                    if (!shouldLog)
                    {
                        int i2 = FindSequenceMasked(biosBytes, grgp2, mask2);
                        if (i2 != -1 && MatchPrefixAt(biosBytes, i2 + CHECK_OFFSET, prefix2))
                            shouldLog = true;
                    }

                    if (shouldLog)
                    {
                        Log("   ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─", ConsoleColor.DarkGray);
                        Log("   Found Gorgon Point CPUID but SMU detection failed\n   Program update may be necessary", ConsoleColor.DarkGray);
                    }
                }
                // Strix Halo 00B70F
                {
                    const int CHECK_OFFSET = 0x320;

                    byte[] stxh = { 0x00, 0x70, 0x0B, 0x15, 0x80 };
                    byte[] mask2 = { 0xFF, 0xFF, 0xFF, 0x00, 0xFF };
                    byte[] prefix = { 0x00, 0x70, 0x0B };

                    int first = FindSequenceMasked(biosBytes, stxh, mask2);
                    if (first != -1 && MatchPrefixAt(biosBytes, first + CHECK_OFFSET, prefix))
                    {
                        Log("   ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─ ─", ConsoleColor.DarkGray);
                        Log("   Found Strix Halo CPUID but SMU detection failed\n   Program update may be necessary", ConsoleColor.DarkGray);
                    }
                }



                Console.Write(Environment.NewLine);
                Console.BackgroundColor = ConsoleColor.DarkBlue;
                Log("                 Credits to RaINi, Reous and PatrickSchur                  ", ConsoleColor.Black);
                Console.ResetColor();


                if (!string.IsNullOrEmpty(archiveChecksum) &&
                    !string.IsNullOrEmpty(biosChecksum))
                {
                    if (useSha256)
                    {
                        Log($"  SHA256: {archiveChecksum}", ConsoleColor.DarkGray);
                    }
                    else if (useChecksum16)
                    {
                        Log($"                          UEFI Checksum : {biosChecksum}", ConsoleColor.DarkGray);
                    }
                }
            }
            //Log("", wait: true);
            Console.ReadLine();
        }

        static double BytesToKB(int bytes)
        {
            return bytes / 1024d;
        }
        static readonly NumberFormatInfo Punkt = new NumberFormatInfo
        {
            NumberGroupSeparator = ".",
            NumberGroupSizes = new[] { 3 }
        };
        static void Log(string message, ConsoleColor color = ConsoleColor.White, bool newLine = true, bool wait = false)
        {
            Console.ForegroundColor = color;
            Console.Write(newLine ? message + Environment.NewLine : message);
            Console.ResetColor();

            if (wait)
            {
                Console.ReadLine();
            }
        }
        static int[] CreateMatchingsTable((byte, bool)[] patternTuple)
        {
            var skipTable = new int[256];
            var wildcards = patternTuple.Select(x => x.Item2).ToArray();
            var lastIndex = patternTuple.Length - 1;

            var diff = lastIndex - Math.Max(Array.LastIndexOf(wildcards, false), 0);
            if (diff == 0)
            {
                diff = 1;
            }

            for (var i = 0; i < skipTable.Length; i++)
            {
                skipTable[i] = diff;
            }

            for (var i = lastIndex - diff; i < lastIndex; i++)
            {
                skipTable[patternTuple[i].Item1] = lastIndex - i;
            }

            return skipTable;
        }
        static List<int> SearchPattern(byte[] data, string pattern, int offset = 0x0)
        {
            if (!data.Any() || string.IsNullOrEmpty(pattern))
            {
                throw new ArgumentException("Data or Pattern is empty");
            }

            var patternTuple = pattern.Split(' ')
                .Select(hex => hex.Contains('?')
                    ? (byte.MinValue, false)
                    : (Convert.ToByte(hex, 16), true))
                .ToArray();

            if (!patternTuple.Any())
            {
                throw new Exception("Failed to parse Pattern");
            }

            if (data.Length < patternTuple.Length)
                throw new ArgumentException("Data cannot be smaller than the Pattern");


            var lastPatternIndex = patternTuple.Length - 1;
            var skipTable = CreateMatchingsTable(patternTuple);
            var adressList = new List<int>();

            for (var i = 0; i <= data.Length - patternTuple.Length; i += Math.Max(skipTable[data[i + lastPatternIndex] & 0xFF], 1))
            {
                for (var j = lastPatternIndex; !patternTuple[j].Item2 || data[i + j] == patternTuple[j].Item1; --j)
                {
                    if (j == 0)
                    {
                        adressList.Add(i + offset);
                        break;
                    }
                }
            }
            return adressList;
        }
        static string? ExtractVersionFromFileName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;

            var name = Path.GetFileNameWithoutExtension(fileName);

            // Optional dritte numerische Gruppe sowie optionales .AS##
            var matches = Regex.Matches(
                name,
                @"\d+\.\d+(?:\.\d+)?(?:\.[A-Z]{2}\d{2})?",
                RegexOptions.IgnoreCase
            );

            if (matches.Count == 0) return null;
            return matches[matches.Count - 1].Value;
        }

        static string ReformatAmiDateToDMY(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return "N/A";

            input = input.Trim();

            string[] formats = new[]
            {
        "M/d/yyyy", "MM/dd/yyyy",
        "M/d/yy", "MM/dd/yy",
        "M-d-yyyy", "MM-dd-yyyy",
        "M.d.yyyy", "MM.dd.yyyy",
        "M/d/yyyy HH:mm:ss", "MM/dd/yyyy HH:mm:ss",
        "M/d/yyyy h:mm tt", "MM/dd/yyyy h:mm tt"
    };

            if (DateTime.TryParseExact(input, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
            {
                // Ausgabe mit Punkten statt Schrägstrichen
                return dt.ToString("dd.MM.yyyy");
            }

            var parts = Regex.Split(input, @"\D+").Where(s => !string.IsNullOrEmpty(s)).ToArray();
            if (parts.Length >= 3)
            {
                if (int.TryParse(parts[0], out int month) &&
                    int.TryParse(parts[1], out int day) &&
                    int.TryParse(parts[2], out int year))
                {
                    if (year < 100) year += (year >= 0 && year <= 50) ? 2000 : 1900;

                    if (day >= 1 && day <= 31 && month >= 1 && month <= 12)
                        return $"{day:D2}.{month:D2}.{year:D4}";

                    if (month >= 1 && month <= 31 && day >= 1 && day <= 12)
                        return $"{month:D2}.{day:D2}.{year:D4}";
                }
            }
            return "N/A";
        }
        static bool ContainsSequenceMasked(byte[] data, byte[] pattern, byte[] mask)
        {
            if (data == null || pattern == null || mask == null ||
                pattern.Length == 0 || data.Length < pattern.Length ||
                pattern.Length != mask.Length)
                return false;

            for (int i = 0; i <= data.Length - pattern.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < pattern.Length; j++)
                {
                    if (mask[j] == 0x00) continue;
                    if (data[i + j] != pattern[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return true;
            }
            return false;
        }
        private static int IndexOfPatternLimited(byte[] data, int start, int end, byte[] pattern)
        {
            for (int i = start; i <= end - pattern.Length; i++)
            {
                int j = 0;
                for (; j < pattern.Length; j++)
                {
                    if (data[i + j] != pattern[j])
                        break;
                }

                if (j == pattern.Length)
                    return i;
            }
            return -1;
        }
        static int FindSequenceMasked(byte[] data, byte[] pattern, byte[] mask)
        {
            if (data == null || pattern == null || mask == null ||
                pattern.Length == 0 || data.Length < pattern.Length ||
                pattern.Length != mask.Length)
                return -1;

            for (int i = 0; i <= data.Length - pattern.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < pattern.Length; j++)
                {
                    if (mask[j] == 0x00) continue;
                    if (data[i + j] != pattern[j]) { match = false; break; }
                }
                if (match) return i;
            }
            return -1;
        }
        static bool MatchPrefixAt(byte[] data, int index, byte[] prefix)
        {
            if (data == null || prefix == null) return false;
            if (prefix.Length == 0) return false;
            if (index < 0 || index + prefix.Length > data.Length) return false;

            for (int i = 0; i < prefix.Length; i++)
                if (data[index + i] != prefix[i]) return false;

            return true;
        }

        static string ComputeSHA256(byte[] data)
        {
            using var sha256 = SHA256.Create();
            return Convert.ToHexString(sha256.ComputeHash(data));
        }
        static ushort ComputeChecksum16(byte[] data)
        {
            uint sum = 0;

            foreach (byte b in data)
            {
                sum += b;
            }

            return (ushort)(sum & 0xFFFF);
        }
        static ushort ComputeChecksum16(Stream stream)
        {
            uint sum = 0;

            int b;

            while ((b = stream.ReadByte()) != -1)
            {
                sum += (byte)b;
            }

            return (ushort)(sum & 0xFFFF);
        }

        static string CenterText(string text, int width)
        {
            if (string.IsNullOrEmpty(text) || text.Length >= width)
                return text;

            int left = (width - text.Length) / 2;
            int right = width - text.Length - left;

            return new string(' ', left) + text + new string(' ', right);
        }



        internal sealed class FoundAndStopException : Exception
        {
            public string Result { get; }
            public FoundAndStopException(string result) : base(result) => Result = result;
        }
        internal sealed class ThrottledArraySegmentStream : Stream
        {
            private readonly byte[] _data;
            private readonly int _start;
            private readonly int _end;
            private readonly int _chunkSize;
            private int _pos;

            public ThrottledArraySegmentStream(byte[] data, int start, int? length = null, int chunkSize = 16384)
            {
                if (data == null) throw new ArgumentNullException(nameof(data));
                if (start < 0 || start > data.Length) throw new ArgumentOutOfRangeException(nameof(start));
                _data = data;
                _start = start;
                _pos = start;
                _end = length.HasValue ? Math.Min(start + length.Value, data.Length) : data.Length;
                _chunkSize = Math.Max(1, chunkSize);
            }

            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override long Length => _end - _start;
            public override long Position { get => _pos - _start; set => Seek(value, SeekOrigin.Begin); }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (buffer == null) throw new ArgumentNullException(nameof(buffer));
                if (offset < 0 || count < 0 || offset + count > buffer.Length) throw new ArgumentOutOfRangeException();
                if (_pos >= _end) return 0;
                int remaining = _end - _pos;
                int toCopy = Math.Min(Math.Min(count, remaining), _chunkSize);
                Buffer.BlockCopy(_data, _pos, buffer, offset, toCopy);
                _pos += toCopy;
                return toCopy;
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                long abs;
                switch (origin)
                {
                    case SeekOrigin.Begin: abs = _start + offset; break;
                    case SeekOrigin.Current: abs = _pos + offset; break;
                    case SeekOrigin.End: abs = _end + offset; break;
                    default: throw new ArgumentOutOfRangeException(nameof(origin));
                }
                if (abs < _start || abs > _end) throw new IOException("Seek out of range.");
                _pos = (int)abs;
                return _pos - _start;
            }

            public override void Flush() { }
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
        internal sealed class CombinedResult
        {
            public string Agesa { get; set; } = string.Empty;
            public string AmiLastWord1 { get; set; } = string.Empty;
            public string AmiLastWord2 { get; set; } = string.Empty;
            public string[] NameWords { get; set; } = Array.Empty<string>();
            public string MbecVersion { get; set; } = string.Empty;
            public string LedVersion { get; set; } = string.Empty;
        }
        internal sealed class CombinedFinderSink : Stream
        {
            private static readonly byte[] PatAgesa = Encoding.ASCII.GetBytes("AGESA!V9");
            private static readonly byte[] PatAmi = { 0x00, 0x00, 0x01, 0x1B, 0x01, 0x00, 0x01, 0x02, 0x03, 0x04, 0x00, 0x02, 0x00, 0x03 };
            private static readonly byte[] PatName = { 0x01, 0x02, 0x03, 0x04, 0x05, 0x09, 0x06, 0xFF, 0x00, 0x0A, 0x00 };
            private static readonly byte[] PatMbec ={ 0x4D, 0x42, 0x45, 0x43};
            private static readonly byte[] PatLED = { 0x41, 0x55, 0x4C, 0x41, 0x33};



            // ---- MBEC ----
            private int _mbMatch;
            private bool _mbFound;
            private byte[] _mbBuf = new byte[64];
            private int _mbLen;
            private bool _mbDone;

            public readonly CombinedResult Result = new CombinedResult();

            // ---- AGESA ----
            private int _agMatch; private bool _agFound; private int _agStrIndex;
            private byte[] _agBuf = new byte[64]; private int _agLen; private bool _agDone;

            // ---- AMI ----
            private const int AmiMaxWordLen = 32; private int _amMatch;
            private byte[] _amCur = new byte[AmiMaxWordLen]; private int _amCurLen;
            private byte[] _amLast1 = new byte[AmiMaxWordLen]; private int _amLast1Len;
            private byte[] _amLast2 = new byte[AmiMaxWordLen]; private int _amLast2Len;
            private byte[] _amBefore1 = new byte[AmiMaxWordLen]; private int _amBefore1Len;
            private byte[] _amBefore2 = new byte[AmiMaxWordLen]; private int _amBefore2Len;
            private bool _amDone;

            // ---- NAME ----
            private int _nmMatch; private bool _nmFound; private int _nmZeroRun;
            private byte[] _nmCur = new byte[64]; private int _nmCurLen;
            private System.Collections.Generic.List<string> _nmWords = new System.Collections.Generic.List<string>();
            private bool _nmDone;

            // ---- LED ----
            private int _ledMatch;
            private bool _ledFound;
            private byte[] _ledBuf = new byte[64];
            private int _ledLen;
            private bool _ledDone;



            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count)
            {
                int end = offset + count;
                for (int i = offset; i < end; i++)
                {
                    byte b = buffer[i];

                    // ---- AGESA ----
                    if (!_agDone)
                    {
                        if (!_agFound)
                        {
                            if (b == PatAgesa[_agMatch])
                            {
                                _agMatch++;
                                if (_agMatch == PatAgesa.Length)
                                {
                                    _agFound = true; _agMatch = 0; _agStrIndex = 0; _agLen = 0;
                                }
                            }
                            else _agMatch = (b == PatAgesa[0]) ? 1 : 0;
                        }
                        else
                        {
                            if (b == 0x00)
                            {
                                if (_agStrIndex == 1)
                                {
                                    Result.Agesa = Encoding.ASCII.GetString(_agBuf, 0, _agLen);
                                    _agDone = true;
                                }
                                _agStrIndex++; _agLen = 0;
                            }
                            else if (_agStrIndex <= 1)
                            {
                                if (_agLen == _agBuf.Length)
                                {
                                    var nb = new byte[_agBuf.Length << 1];
                                    Buffer.BlockCopy(_agBuf, 0, nb, 0, _agBuf.Length);
                                    _agBuf = nb;
                                }
                                _agBuf[_agLen++] = b;
                            }
                        }
                    }

                    // ---- AMI ----
                    if (!_amDone)
                    {
                        // 1. C-Wörter immer mitschneiden
                        if (b == 0x00)
                        {
                            if (_amCurLen > 0)
                            {
                                Buffer.BlockCopy(_amLast1, 0, _amLast2, 0, AmiMaxWordLen);
                                _amLast2Len = _amLast1Len;

                                Buffer.BlockCopy(_amCur, 0, _amLast1, 0, _amCurLen);
                                _amLast1Len = _amCurLen;

                                _amCurLen = 0;
                            }
                        }
                        else
                        {
                            if (_amCurLen < AmiMaxWordLen)
                            {
                                _amCur[_amCurLen++] = b;
                            }
                        }
                        if (_amMatch == 0)
                        {
                            if (b == PatAmi[0])
                            {
                                _amMatch = 1;

                                Buffer.BlockCopy(_amLast2, 0, _amBefore1, 0, AmiMaxWordLen);
                                _amBefore1Len = _amLast2Len;

                                Buffer.BlockCopy(_amLast1, 0, _amBefore2, 0, AmiMaxWordLen);
                                _amBefore2Len = _amLast1Len;
                            }
                        }
                        else
                        {
                            if (b == PatAmi[_amMatch])
                            {
                                _amMatch++;

                                if (_amMatch == PatAmi.Length)
                                {
                                    Result.AmiLastWord1 = (_amBefore1Len > 0)
                                        ? Encoding.ASCII.GetString(_amBefore1, 0, _amBefore1Len)
                                        : string.Empty;

                                    Result.AmiLastWord2 = (_amBefore2Len > 0)
                                        ? Encoding.ASCII.GetString(_amBefore2, 0, _amBefore2Len)
                                        : string.Empty;

                                    _amDone = true;
                                }
                            }
                            else
                            {
                                _amMatch = (b == PatAmi[0]) ? 1 : 0;

                                if (_amMatch == 1)
                                {
                                    Buffer.BlockCopy(_amLast2, 0, _amBefore1, 0, AmiMaxWordLen);
                                    _amBefore1Len = _amLast2Len;

                                    Buffer.BlockCopy(_amLast1, 0, _amBefore2, 0, AmiMaxWordLen);
                                    _amBefore2Len = _amLast1Len;
                                }
                            }
                        }

                    }

                    // ---- NAME ----
                    if (!_nmDone)
                    {
                        if (!_nmFound)
                        {
                            if (PatName[_nmMatch] == 0xFF || b == PatName[_nmMatch])
                            {
                                _nmMatch++;
                                if (_nmMatch == PatName.Length)
                                {
                                    _nmFound = true;
                                    _nmMatch = 0;
                                    _nmZeroRun = 0;
                                    _nmCurLen = 0;
                                    _nmWords.Clear();
                                }
                            }
                            else
                            {
                                _nmMatch = (b == PatName[0]) ? 1 : 0;
                            }
                        }
                        else
                        {
                            if (b == 0x00)
                            {
                                _nmZeroRun++;

                                if (_nmCurLen > 0)
                                {
                                    var w = Encoding.ASCII.GetString(_nmCur, 0, _nmCurLen);
                                    if (!string.IsNullOrEmpty(w))
                                        _nmWords.Add(w);

                                    _nmCurLen = 0;
                                }

                                if (_nmWords.Count >= 2)
                                {
                                    Result.NameWords = _nmWords.ToArray();
                                    _nmDone = true;
                                }
                            }
                            else
                            {
                                _nmZeroRun = 0;
                                if (_nmCurLen == _nmCur.Length)
                                {
                                    var nb = new byte[_nmCur.Length << 1];
                                    Buffer.BlockCopy(_nmCur, 0, nb, 0, _nmCur.Length);
                                    _nmCur = nb;
                                }
                                _nmCur[_nmCurLen++] = b;
                            }
                        }
                    }

                    // ---- MBEC ----
                    if (!_mbDone)
                    {
                        if (!_mbFound)
                        {
                            if (b == PatMbec[_mbMatch])
                            {
                                _mbMatch++;

                                if (_mbMatch == PatMbec.Length)
                                {
                                    _mbFound = true;
                                    _mbLen = 0;
                                    _mbBuf[_mbLen++] = (byte)'M';
                                    _mbBuf[_mbLen++] = (byte)'B';
                                    _mbBuf[_mbLen++] = (byte)'E';
                                    _mbBuf[_mbLen++] = (byte)'C';
                                }
                            }
                            else
                            {
                                _mbMatch = (b == PatMbec[0]) ? 1 : 0;
                            }
                        }
                        else
                        {
                            if (b >= 0x20 && b <= 0x7E)
                            {
                                if (_mbLen < _mbBuf.Length)
                                {
                                    _mbBuf[_mbLen++] = b;
                                }
                            }
                            else
                            {
                                string text = Encoding.ASCII.GetString(_mbBuf, 0, _mbLen);
                                string[] parts = text.Split('-');

                                if (parts.Length >= 3)
                                {
                                    Result.MbecVersion = parts[1] + "-" + parts[2];
                                }
                                _mbDone = true;
                            }
                        }
                    }
                    // ---- LED ----
                    if (!_ledDone)
                    {
                        if (!_ledFound)
                        {
                            if (b == PatLED[_ledMatch])
                            {
                                _ledMatch++;

                                if (_ledMatch == PatLED.Length)
                                {
                                    _ledFound = true;

                                    _ledLen = 0;
                                    _ledBuf[_ledLen++] = (byte)'A';
                                    _ledBuf[_ledLen++] = (byte)'U';
                                    _ledBuf[_ledLen++] = (byte)'L';
                                    _ledBuf[_ledLen++] = (byte)'A';
                                    _ledBuf[_ledLen++] = (byte)'3';
                                }
                            }
                            else
                            {
                                _ledMatch = (b == PatLED[0]) ? 1 : 0;
                            }
                        }
                        else
                        {
                            if (b >= 0x20 && b <= 0x7E)
                            {
                                if (_ledLen < _ledBuf.Length)
                                {
                                    _ledBuf[_ledLen++] = b;
                                }
                            }
                            else
                            {
                                string text = Encoding.ASCII.GetString(_ledBuf, 0, _ledLen);
                                string[] parts = text.Split('-');

                                if (parts.Length >= 3)
                                {
                                    Result.LedVersion = parts[1] + "-" + parts[2];
                                }

                                _ledDone = true;
                            }
                        }
                    }

                    if (_agDone && _amDone && _nmDone && _mbDone && _ledDone)
                            throw new FoundAndStopException("all");
                }
            }
        }
        internal static class AgesaLzmaScanner
        {
            private static readonly byte[] GuidBytes = { 0x93, 0xFD, 0x21, 0x9E, 0x72, 0x9C, 0x15, 0x4C, 0x8C, 0x4B, 0xE7, 0x7F, 0x1D, 0xB2, 0xD7, 0x92 };
            private static readonly byte[] LzmaHeaderPattern = { 0x5D, 0x00, 0x00, 0x00, 0x01 };
            private static int IndexOfPattern(byte[] data, int start, byte[] pattern)
            {
                if (data == null || pattern == null || pattern.Length == 0)
                    return -1;

                for (int i = start; i <= data.Length - pattern.Length; i++)
                {
                    int j = 0;
                    for (; j < pattern.Length; j++)
                    {
                        if (data[i + j] != pattern[j])
                            break;
                    }

                    if (j == pattern.Length)
                        return i;
                }

                return -1;
            }
            public static CombinedResult? TryFindAgesaAndAmiInLzma(byte[] bios)
            {


                if (bios == null || bios.Length < 32) return null;

                int guidAt = IndexOfGuidBMH(bios, GuidBytes);
                if (guidAt < 0) return null;

                int searchStart = guidAt + GuidBytes.Length;
                int searchEnd = Math.Min(bios.Length, searchStart + 0x100);

                int lzmaStart = IndexOfPatternLimited(bios, searchStart, searchEnd, LzmaHeaderPattern);
                if (lzmaStart < 0)
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine("           Couldn't find LZMA Header to read further UEFI infos\n                     Program update may be necessary.");
                    Console.ResetColor();
                    return null;
                }

                if (lzmaStart + 13 > bios.Length) return null;

                using (var src = new ThrottledArraySegmentStream(bios, lzmaStart, null, 4096))
                {
                    // --- LZMA-Alone Header ---
                    byte[] props = new byte[5];
                    if (src.Read(props, 0, 5) != 5) return null;

                    byte[] sizeBuf = new byte[8];
                    if (src.Read(sizeBuf, 0, 8) != 8) return null;

                    long outSize;
                    bool allFF = true;
                    for (int i = 0; i < 8; i++)
                        if (sizeBuf[i] != 0xFF) { allFF = false; break; }

                    if (allFF)
                        outSize = -1;
                    else
                    {
                        ulong u = BitConverter.ToUInt64(sizeBuf, 0);
                        outSize = (u <= long.MaxValue) ? (long)u : -1;
                    }

                    try
                    {
                        using (var lz = new LzmaStream(props, src, -1, outSize))
                        {
                            var sink = new CombinedFinderSink();
                            byte[] buf = new byte[8192];
                            int r;

                            try
                            {
                                while ((r = lz.Read(buf, 0, buf.Length)) > 0)
                                    sink.Write(buf, 0, r);
                            }
                            catch (FoundAndStopException)
                            {
                                return sink.Result;
                            }

                            if (!string.IsNullOrEmpty(sink.Result?.Agesa) ||
                                !string.IsNullOrEmpty(sink.Result?.AmiLastWord1) ||
                                !string.IsNullOrEmpty(sink.Result?.AmiLastWord2) ||
                                !string.IsNullOrEmpty(sink.Result?.MbecVersion) ||
                                !string.IsNullOrEmpty(sink.Result?.LedVersion) ||
                                (sink.Result?.NameWords != null && sink.Result.NameWords.Length > 0))
                            {
                                return sink.Result;
                            }
                        }
                    }
                    catch
                    {
                    }
                }



                return null;
            }



            private static int IndexOfGuidBMH(byte[] data, byte[] needle)
            {
                int n = data.Length, m = needle.Length;
                if (m == 0) return 0;
                if (n < m) return -1;

                int[] shift = new int[256];
                for (int i = 0; i < shift.Length; i++) shift[i] = m;
                for (int i = 0; i < m - 1; i++) shift[needle[i]] = m - 1 - i;

                int pos = 0;
                byte last = needle[m - 1];
                while (pos <= n - m)
                {
                    if (data[pos + m - 1] == last)
                    {
                        int j = m - 2;
                        while (j >= 0 && data[pos + j] == needle[j]) j--;
                        if (j < 0) return pos;
                    }
                    pos += shift[data[pos + m - 1]];
                }
                return -1;
            }






        }
    }
}
