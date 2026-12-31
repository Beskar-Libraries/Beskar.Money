using System.Collections.Frozen;
using System.Collections.Immutable;
using Beskar.Money.Contracts.Enums;
using Beskar.Money.Contracts.Exceptions;
using Beskar.Money.Contracts.Models;

namespace Beskar.Money.Contracts.Registry;

/// <summary>
/// High-performance O(1) ISO 4217 currency metadata registry supporting numeric lookup and zero-allocation 3-letter parsing.
/// </summary>
public static class CurrencyRegistry
{
   private const int TableSize = 1000;

   private static readonly CurrencyMetadata[] MetadataByNumeric;
   private static readonly ImmutableArray<CurrencyMetadata> AllMetadata;
   private static readonly FrozenDictionary<int, CurrencyCode> PackedAlphaLookup;

   static CurrencyRegistry()
   {
      MetadataByNumeric = BuildTable(out AllMetadata, out PackedAlphaLookup);
   }

   /// <summary>Gets all registered ISO 4217 currency metadata entries.</summary>
   public static ImmutableArray<CurrencyMetadata> All => AllMetadata;

   /// <summary>Returns <see langword="true"/> when <paramref name="code"/> is a defined ISO 4217 currency (excluding <see cref="CurrencyCode.None"/>).</summary>
   public static bool IsDefined(CurrencyCode code)
   {
      var index = (ushort)code;
      return index > 0 && index < TableSize && MetadataByNumeric[index].IsValid;
   }

   /// <summary>Attempts to retrieve ISO 4217 metadata for <paramref name="code"/> in O(1) time.</summary>
   public static bool TryGetMetadata(CurrencyCode code, out CurrencyMetadata metadata)
   {
      var index = (ushort)code;

      if (index > 0 && index < TableSize)
      {
         var entry = MetadataByNumeric[index];

         if (entry.IsValid)
         {
            metadata = entry;
            return true;
         }
      }

      metadata = default;
      return false;
   }

   /// <summary>Retrieves ISO 4217 metadata for <paramref name="code"/> or throws <see cref="InvalidCurrencyException"/>.</summary>
   public static CurrencyMetadata GetMetadata(CurrencyCode code)
   {
      if (TryGetMetadata(code, out var metadata))
      {
         return metadata;
      }

      throw new InvalidCurrencyException(code, nameof(code));
   }

   /// <summary>Gets the minor-unit decimal digit count (0, 2, 3, or 4) for <paramref name="code"/>.</summary>
   public static byte GetMinorUnitDigits(CurrencyCode code)
      => GetMetadata(code).MinorUnitDigits;

   /// <summary>Gets the integer minor-unit scale factor (1, 100, 1000, or 10000) for <paramref name="code"/>.</summary>
   public static long GetMinorUnitFactor(CurrencyCode code)
      => GetMetadata(code).MinorUnitFactor;

   /// <summary>Attempts to resolve an ISO 4217 numeric code (for example <c>978</c> for EUR) in O(1) time.</summary>
   public static bool TryFromNumericCode(ushort numericCode, out CurrencyCode code)
   {
      if (numericCode > 0 && numericCode < TableSize)
      {
         var entry = MetadataByNumeric[numericCode];

         if (entry.IsValid)
         {
            code = entry.Code;
            return true;
         }
      }

      code = CurrencyCode.None;
      return false;
   }

   /// <summary>Parses a 3-letter ASCII ISO 4217 alphabetic currency code (case-insensitive) without heap allocations.</summary>
   public static bool TryParseCode(ReadOnlySpan<char> alphaCode, out CurrencyCode code)
   {
      if (alphaCode.Length != 3)
      {
         code = CurrencyCode.None;
         return false;
      }

      var c0 = ToUpperAscii(alphaCode[0]);
      var c1 = ToUpperAscii(alphaCode[1]);
      var c2 = ToUpperAscii(alphaCode[2]);

      if (c0 < 0 || c1 < 0 || c2 < 0)
      {
         code = CurrencyCode.None;
         return false;
      }

      var packed = (c0 << 16) | (c1 << 8) | c2;
      return PackedAlphaLookup.TryGetValue(packed, out code);
   }

   /// <summary>Parses a 3-byte UTF-8 ASCII ISO 4217 alphabetic currency code (case-insensitive) without heap allocations.</summary>
   public static bool TryParseCode(ReadOnlySpan<byte> utf8AlphaCode, out CurrencyCode code)
   {
      if (utf8AlphaCode.Length != 3)
      {
         code = CurrencyCode.None;
         return false;
      }

      var c0 = ToUpperAscii(utf8AlphaCode[0]);
      var c1 = ToUpperAscii(utf8AlphaCode[1]);
      var c2 = ToUpperAscii(utf8AlphaCode[2]);

      if (c0 < 0 || c1 < 0 || c2 < 0)
      {
         code = CurrencyCode.None;
         return false;
      }

      var packed = (c0 << 16) | (c1 << 8) | c2;
      return PackedAlphaLookup.TryGetValue(packed, out code);
   }

   private static int ToUpperAscii(char ch)
   {
      if (ch is >= 'A' and <= 'Z')
      {
         return ch;
      }

      if (ch is >= 'a' and <= 'z')
      {
         return ch - 32;
      }

      return -1;
   }

   private static int ToUpperAscii(byte b)
   {
      if (b is >= (byte)'A' and <= (byte)'Z')
      {
         return b;
      }

      if (b is >= (byte)'a' and <= (byte)'z')
      {
         return b - 32;
      }

      return -1;
   }

   private static long PowerOf10(byte digits)
      => digits switch
      {
         0 => 1L,
         1 => 10L,
         2 => 100L,
         3 => 1_000L,
         4 => 10_000L,
         _ => throw new ArgumentOutOfRangeException(nameof(digits))
      };

   private static CurrencyMetadata[] BuildTable(
      out ImmutableArray<CurrencyMetadata> allList,
      out FrozenDictionary<int, CurrencyCode> alphaMap)
   {
      var table = new CurrencyMetadata[TableSize];
      var listBuilder = ImmutableArray.CreateBuilder<CurrencyMetadata>(170);
      var dict = new Dictionary<int, CurrencyCode>(170);

      void Register(CurrencyCode code, byte digits, string symbol, string name, bool isPseudo = false)
      {
         var numeric = (ushort)code;
         var entry = new CurrencyMetadata(code, numeric, digits, PowerOf10(digits), symbol, name, true, isPseudo);
         table[numeric] = entry;
         listBuilder.Add(entry);

         var alpha = code.ToFastString();
         var packed = (alpha[0] << 16) | (alpha[1] << 8) | alpha[2];
         dict[packed] = code;
      }

      Register(CurrencyCode.ALL, 2, "L", "Albanian Lek");
      Register(CurrencyCode.DZD, 2, "DA", "Algerian Dinar");
      Register(CurrencyCode.ARS, 2, "$", "Argentine Peso");
      Register(CurrencyCode.AUD, 2, "A$", "Australian Dollar");
      Register(CurrencyCode.BSD, 2, "B$", "Bahamian Dollar");
      Register(CurrencyCode.BHD, 3, "BD", "Bahraini Dinar");
      Register(CurrencyCode.BDT, 2, "৳", "Bangladeshi Taka");
      Register(CurrencyCode.AMD, 2, "֏", "Armenian Dram");
      Register(CurrencyCode.BBD, 2, "Bds$", "Barbados Dollar");
      Register(CurrencyCode.BMD, 2, "BD$", "Bermudian Dollar");
      Register(CurrencyCode.BTN, 2, "Nu.", "Bhutanese Ngultrum");
      Register(CurrencyCode.BOB, 2, "Bs.", "Boliviano");
      Register(CurrencyCode.BWP, 2, "P", "Botswana Pula");
      Register(CurrencyCode.BZD, 2, "BZ$", "Belize Dollar");
      Register(CurrencyCode.SBD, 2, "SI$", "Solomon Islands Dollar");
      Register(CurrencyCode.BND, 2, "B$", "Brunei Dollar");
      Register(CurrencyCode.MMK, 2, "K", "Myanmar Kyat");
      Register(CurrencyCode.BIF, 0, "FBu", "Burundi Franc");
      Register(CurrencyCode.KHR, 2, "៛", "Cambodian Riel");
      Register(CurrencyCode.CAD, 2, "CA$", "Canadian Dollar");
      Register(CurrencyCode.CVE, 2, "Esc", "Cabo Verde Escudo");
      Register(CurrencyCode.KYD, 2, "CI$", "Cayman Islands Dollar");
      Register(CurrencyCode.LKR, 2, "Rs", "Sri Lanka Rupee");
      Register(CurrencyCode.CLP, 0, "$", "Chilean Peso");
      Register(CurrencyCode.CNY, 2, "¥", "Yuan Renminbi");
      Register(CurrencyCode.COP, 2, "$", "Colombian Peso");
      Register(CurrencyCode.KMF, 0, "CF", "Comorian Franc");
      Register(CurrencyCode.CRC, 2, "₡", "Costa Rican Colon");
      Register(CurrencyCode.CUP, 2, "$", "Cuban Peso");
      Register(CurrencyCode.CZK, 2, "Kč", "Czech Koruna");
      Register(CurrencyCode.DKK, 2, "kr", "Danish Krone");
      Register(CurrencyCode.DOP, 2, "RD$", "Dominican Peso");
      Register(CurrencyCode.SVC, 2, "₡", "El Salvador Colon");
      Register(CurrencyCode.ETB, 2, "Br", "Ethiopian Birr");
      Register(CurrencyCode.ERN, 2, "Nfk", "Eritrean Nakfa");
      Register(CurrencyCode.FKP, 2, "£", "Falkland Islands Pound");
      Register(CurrencyCode.FJD, 2, "FJ$", "Fiji Dollar");
      Register(CurrencyCode.DJF, 0, "Fdj", "Djibouti Franc");
      Register(CurrencyCode.GMD, 2, "D", "Gambian Dalasi");
      Register(CurrencyCode.GIP, 2, "£", "Gibraltar Pound");
      Register(CurrencyCode.GTQ, 2, "Q", "Guatemalan Quetzal");
      Register(CurrencyCode.GNF, 0, "FG", "Guinean Franc");
      Register(CurrencyCode.GYD, 2, "G$", "Guyana Dollar");
      Register(CurrencyCode.HTG, 2, "G", "Haitian Gourde");
      Register(CurrencyCode.HNL, 2, "L", "Honduran Lempira");
      Register(CurrencyCode.HKD, 2, "HK$", "Hong Kong Dollar");
      Register(CurrencyCode.HUF, 2, "Ft", "Hungarian Forint");
      Register(CurrencyCode.ISK, 0, "kr", "Iceland Krona");
      Register(CurrencyCode.INR, 2, "₹", "Indian Rupee");
      Register(CurrencyCode.IDR, 2, "Rp", "Indonesian Rupiah");
      Register(CurrencyCode.IRR, 2, "﷼", "Iranian Rial");
      Register(CurrencyCode.IQD, 3, "IQD", "Iraqi Dinar");
      Register(CurrencyCode.ILS, 2, "₪", "New Israeli Sheqel");
      Register(CurrencyCode.JMD, 2, "J$", "Jamaican Dollar");
      Register(CurrencyCode.JPY, 0, "¥", "Japanese Yen");
      Register(CurrencyCode.KZT, 2, "₸", "Kazakhstani Tenge");
      Register(CurrencyCode.JOD, 3, "JD", "Jordanian Dinar");
      Register(CurrencyCode.KES, 2, "KSh", "Kenyan Shilling");
      Register(CurrencyCode.KPW, 2, "₩", "North Korean Won");
      Register(CurrencyCode.KRW, 0, "₩", "South Korean Won");
      Register(CurrencyCode.KWD, 3, "KD", "Kuwaiti Dinar");
      Register(CurrencyCode.KGS, 2, "лв", "Kyrgyzstani Som");
      Register(CurrencyCode.LAK, 2, "₭", "Lao Kip");
      Register(CurrencyCode.LBP, 2, "L£", "Lebanese Pound");
      Register(CurrencyCode.LSL, 2, "L", "Lesotho Loti");
      Register(CurrencyCode.LRD, 2, "L$", "Liberian Dollar");
      Register(CurrencyCode.LYD, 3, "LD", "Libyan Dinar");
      Register(CurrencyCode.MOP, 2, "MOP$", "Macanese Pataca");
      Register(CurrencyCode.MWK, 2, "MK", "Malawi Kwacha");
      Register(CurrencyCode.MYR, 2, "RM", "Malaysian Ringgit");
      Register(CurrencyCode.MVR, 2, "Rf", "Maldivian Rufiyaa");
      Register(CurrencyCode.MUR, 2, "Rs", "Mauritius Rupee");
      Register(CurrencyCode.MXN, 2, "MX$", "Mexican Peso");
      Register(CurrencyCode.MNT, 2, "₮", "Mongolian Tugrik");
      Register(CurrencyCode.MDL, 2, "L", "Moldovan Leu");
      Register(CurrencyCode.MAD, 2, "MAD", "Moroccan Dirham");
      Register(CurrencyCode.OMR, 3, "RO", "Rial Omani");
      Register(CurrencyCode.NAD, 2, "N$", "Namibia Dollar");
      Register(CurrencyCode.NPR, 2, "Rs", "Nepalese Rupee");
      Register(CurrencyCode.XCG, 2, "Cg", "Caribbean Guilder");
      Register(CurrencyCode.AWG, 2, "ƒ", "Aruban Florin");
      Register(CurrencyCode.VUV, 0, "VT", "Vanuatu Vatu");
      Register(CurrencyCode.NZD, 2, "NZ$", "New Zealand Dollar");
      Register(CurrencyCode.NIO, 2, "C$", "Nicaraguan Cordoba Oro");
      Register(CurrencyCode.NGN, 2, "₦", "Nigerian Naira");
      Register(CurrencyCode.NOK, 2, "kr", "Norwegian Krone");
      Register(CurrencyCode.PKR, 2, "Rs", "Pakistan Rupee");
      Register(CurrencyCode.PAB, 2, "B/.", "Panamanian Balboa");
      Register(CurrencyCode.PGK, 2, "K", "Papua New Guinea Kina");
      Register(CurrencyCode.PYG, 0, "₲", "Paraguayan Guarani");
      Register(CurrencyCode.PEN, 2, "S/", "Peruvian Sol");
      Register(CurrencyCode.PHP, 2, "₱", "Philippine Peso");
      Register(CurrencyCode.QAR, 2, "QR", "Qatari Rial");
      Register(CurrencyCode.RUB, 2, "₽", "Russian Ruble");
      Register(CurrencyCode.RWF, 0, "FRw", "Rwanda Franc");
      Register(CurrencyCode.SHP, 2, "£", "Saint Helena Pound");
      Register(CurrencyCode.SAR, 2, "SAR", "Saudi Riyal");
      Register(CurrencyCode.SCR, 2, "Rs", "Seychelles Rupee");
      Register(CurrencyCode.SGD, 2, "S$", "Singapore Dollar");
      Register(CurrencyCode.VND, 0, "₫", "Vietnamese Dong");
      Register(CurrencyCode.SOS, 2, "Sh", "Somali Shilling");
      Register(CurrencyCode.ZAR, 2, "R", "South African Rand");
      Register(CurrencyCode.SSP, 2, "£", "South Sudanese Pound");
      Register(CurrencyCode.SZL, 2, "E", "Eswatini Lilangeni");
      Register(CurrencyCode.SEK, 2, "kr", "Swedish Krona");
      Register(CurrencyCode.CHF, 2, "CHF", "Swiss Franc");
      Register(CurrencyCode.SYP, 2, "£S", "Syrian Pound");
      Register(CurrencyCode.THB, 2, "฿", "Thai Baht");
      Register(CurrencyCode.TOP, 2, "T$", "Tongan Paanga");
      Register(CurrencyCode.TTD, 2, "TT$", "Trinidad and Tobago Dollar");
      Register(CurrencyCode.AED, 2, "AED", "UAE Dirham");
      Register(CurrencyCode.TND, 3, "DT", "Tunisian Dinar");
      Register(CurrencyCode.UGX, 0, "USh", "Uganda Shilling");
      Register(CurrencyCode.MKD, 2, "ден", "Macedonian Denar");
      Register(CurrencyCode.EGP, 2, "E£", "Egyptian Pound");
      Register(CurrencyCode.GBP, 2, "£", "Pound Sterling");
      Register(CurrencyCode.TZS, 2, "TSh", "Tanzanian Shilling");
      Register(CurrencyCode.USD, 2, "$", "US Dollar");
      Register(CurrencyCode.UYU, 2, "$U", "Peso Uruguayo");
      Register(CurrencyCode.UZS, 2, "so'm", "Uzbekistan Sum");
      Register(CurrencyCode.WST, 2, "WS$", "Samoan Tala");
      Register(CurrencyCode.YER, 2, "﷼", "Yemeni Rial");
      Register(CurrencyCode.TWD, 2, "NT$", "New Taiwan Dollar");
      Register(CurrencyCode.ZWG, 2, "ZiG", "Zimbabwe Gold");
      Register(CurrencyCode.SLE, 2, "Le", "Sierra Leonean Leone");
      Register(CurrencyCode.VED, 2, "Bs.D", "Venezuelan Bolivar Digital");
      Register(CurrencyCode.UYW, 4, "UYW", "Unidad Previsional");
      Register(CurrencyCode.VES, 2, "Bs.S", "Venezuelan Bolivar Soberano");
      Register(CurrencyCode.MRU, 2, "UM", "Mauritanian Ouguiya");
      Register(CurrencyCode.STN, 2, "Db", "Sao Tome and Principe Dobra");
      Register(CurrencyCode.BYN, 2, "Br", "Belarusian Ruble");
      Register(CurrencyCode.TMT, 2, "m", "Turkmenistan New Manat");
      Register(CurrencyCode.GHS, 2, "₵", "Ghana Cedi");
      Register(CurrencyCode.SDG, 2, "SDG", "Sudanese Pound");
      Register(CurrencyCode.RSD, 2, "din.", "Serbian Dinar");
      Register(CurrencyCode.MZN, 2, "MT", "Mozambique Metical");
      Register(CurrencyCode.AZN, 2, "₼", "Azerbaijan Manat");
      Register(CurrencyCode.RON, 2, "lei", "Romanian Leu");
      Register(CurrencyCode.TRY, 2, "₺", "Turkish Lira");
      Register(CurrencyCode.XAF, 0, "FCFA", "CFA Franc BEAC");
      Register(CurrencyCode.XCD, 2, "EC$", "East Caribbean Dollar");
      Register(CurrencyCode.XOF, 0, "CFA", "CFA Franc BCEAO");
      Register(CurrencyCode.XPF, 0, "₣", "CFP Franc");
      Register(CurrencyCode.XAU, 0, "XAU", "Gold", isPseudo: true);
      Register(CurrencyCode.XDR, 0, "XDR", "SDR", isPseudo: true);
      Register(CurrencyCode.XAG, 0, "XAG", "Silver", isPseudo: true);
      Register(CurrencyCode.XPT, 0, "XPT", "Platinum", isPseudo: true);
      Register(CurrencyCode.XTS, 2, "XTS", "Testing Currency", isPseudo: true);
      Register(CurrencyCode.XPD, 0, "XPD", "Palladium", isPseudo: true);
      Register(CurrencyCode.ZMW, 2, "ZK", "Zambian Kwacha");
      Register(CurrencyCode.SRD, 2, "SR$", "Surinam Dollar");
      Register(CurrencyCode.MGA, 2, "Ar", "Malagasy Ariary");
      Register(CurrencyCode.AFN, 2, "؋", "Afghan Afghani");
      Register(CurrencyCode.TJS, 2, "SM", "Tajikistani Somoni");
      Register(CurrencyCode.AOA, 2, "Kz", "Angolan Kwanza");
      Register(CurrencyCode.BGN, 2, "лв", "Bulgarian Lev");
      Register(CurrencyCode.CDF, 2, "FC", "Congolese Franc");
      Register(CurrencyCode.BAM, 2, "KM", "Convertible Mark");
      Register(CurrencyCode.EUR, 2, "€", "Euro");
      Register(CurrencyCode.UAH, 2, "₴", "Ukrainian Hryvnia");
      Register(CurrencyCode.GEL, 2, "₾", "Georgian Lari");
      Register(CurrencyCode.PLN, 2, "zł", "Polish Zloty");
      Register(CurrencyCode.BRL, 2, "R$", "Brazilian Real");
      Register(CurrencyCode.CLF, 4, "UF", "Unidad de Fomento");
      Register(CurrencyCode.XXX, 0, "XXX", "No Currency", isPseudo: true);

      allList = listBuilder.ToImmutable();
      alphaMap = dict.ToFrozenDictionary();
      return table;
   }
}
