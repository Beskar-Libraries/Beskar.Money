using System.Text.Json.Serialization;
using Beskar.Memory.Code.EnumGenerator.Attributes;
using Beskar.Money.Contracts.Serialization;

namespace Beskar.Money.Contracts.Enums;

/// <summary>
/// ISO 4217 three-letter currency codes backed by their official ISO 4217 numeric identifiers.
/// </summary>
[FastEnum]
[JsonConverter(typeof(CurrencyCodeJsonConverter))]
public enum CurrencyCode : ushort
{
   /// <summary>Unspecified or uninitialized currency.</summary>
   None = 0,

   /// <summary>Albanian Lek.</summary>
   ALL = 8,

   /// <summary>Algerian Dinar.</summary>
   DZD = 12,

   /// <summary>Argentine Peso.</summary>
   ARS = 32,

   /// <summary>Australian Dollar.</summary>
   AUD = 36,

   /// <summary>Bahamian Dollar.</summary>
   BSD = 44,

   /// <summary>Bahraini Dinar (3 minor unit digits).</summary>
   BHD = 48,

   /// <summary>Bangladeshi Taka.</summary>
   BDT = 50,

   /// <summary>Armenian Dram.</summary>
   AMD = 51,

   /// <summary>Barbados Dollar.</summary>
   BBD = 52,

   /// <summary>Bermudian Dollar.</summary>
   BMD = 60,

   /// <summary>Bhutanese Ngultrum.</summary>
   BTN = 64,

   /// <summary>Boliviano.</summary>
   BOB = 68,

   /// <summary>Botswana Pula.</summary>
   BWP = 72,

   /// <summary>Belize Dollar.</summary>
   BZD = 84,

   /// <summary>Solomon Islands Dollar.</summary>
   SBD = 90,

   /// <summary>Brunei Dollar.</summary>
   BND = 96,

   /// <summary>Myanmar Kyat.</summary>
   MMK = 104,

   /// <summary>Burundi Franc (0 minor unit digits).</summary>
   BIF = 108,

   /// <summary>Cambodian Riel.</summary>
   KHR = 116,

   /// <summary>Canadian Dollar.</summary>
   CAD = 124,

   /// <summary>Cabo Verde Escudo.</summary>
   CVE = 132,

   /// <summary>Cayman Islands Dollar.</summary>
   KYD = 136,

   /// <summary>Sri Lanka Rupee.</summary>
   LKR = 144,

   /// <summary>Chilean Peso (0 minor unit digits).</summary>
   CLP = 152,

   /// <summary>Yuan Renminbi.</summary>
   CNY = 156,

   /// <summary>Colombian Peso.</summary>
   COP = 170,

   /// <summary>Comorian Franc (0 minor unit digits).</summary>
   KMF = 174,

   /// <summary>Costa Rican Colon.</summary>
   CRC = 188,

   /// <summary>Cuban Peso.</summary>
   CUP = 192,

   /// <summary>Czech Koruna.</summary>
   CZK = 203,

   /// <summary>Danish Krone.</summary>
   DKK = 208,

   /// <summary>Dominican Peso.</summary>
   DOP = 214,

   /// <summary>El Salvador Colon.</summary>
   SVC = 222,

   /// <summary>Ethiopian Birr.</summary>
   ETB = 230,

   /// <summary>Eritrean Nakfa.</summary>
   ERN = 232,

   /// <summary>Falkland Islands Pound.</summary>
   FKP = 238,

   /// <summary>Fiji Dollar.</summary>
   FJD = 242,

   /// <summary>Djibouti Franc (0 minor unit digits).</summary>
   DJF = 262,

   /// <summary>Gambian Dalasi.</summary>
   GMD = 270,

   /// <summary>Gibraltar Pound.</summary>
   GIP = 292,

   /// <summary>Guatemalan Quetzal.</summary>
   GTQ = 320,

   /// <summary>Guinean Franc (0 minor unit digits).</summary>
   GNF = 324,

   /// <summary>Guyana Dollar.</summary>
   GYD = 328,

   /// <summary>Haitian Gourde.</summary>
   HTG = 332,

   /// <summary>Honduran Lempira.</summary>
   HNL = 340,

   /// <summary>Hong Kong Dollar.</summary>
   HKD = 344,

   /// <summary>Hungarian Forint.</summary>
   HUF = 348,

   /// <summary>Iceland Krona (0 minor unit digits).</summary>
   ISK = 352,

   /// <summary>Indian Rupee.</summary>
   INR = 356,

   /// <summary>Indonesian Rupiah.</summary>
   IDR = 360,

   /// <summary>Iranian Rial.</summary>
   IRR = 364,

   /// <summary>Iraqi Dinar (3 minor unit digits).</summary>
   IQD = 368,

   /// <summary>New Israeli Sheqel.</summary>
   ILS = 376,

   /// <summary>Jamaican Dollar.</summary>
   JMD = 388,

   /// <summary>Japanese Yen (0 minor unit digits).</summary>
   JPY = 392,

   /// <summary>Kazakhstani Tenge.</summary>
   KZT = 398,

   /// <summary>Jordanian Dinar (3 minor unit digits).</summary>
   JOD = 400,

   /// <summary>Kenyan Shilling.</summary>
   KES = 404,

   /// <summary>North Korean Won.</summary>
   KPW = 408,

   /// <summary>South Korean Won (0 minor unit digits).</summary>
   KRW = 410,

   /// <summary>Kuwaiti Dinar (3 minor unit digits).</summary>
   KWD = 414,

   /// <summary>Kyrgyzstani Som.</summary>
   KGS = 417,

   /// <summary>Lao Kip.</summary>
   LAK = 418,

   /// <summary>Lebanese Pound.</summary>
   LBP = 422,

   /// <summary>Lesotho Loti.</summary>
   LSL = 426,

   /// <summary>Liberian Dollar.</summary>
   LRD = 430,

   /// <summary>Libyan Dinar (3 minor unit digits).</summary>
   LYD = 434,

   /// <summary>Macanese Pataca.</summary>
   MOP = 446,

   /// <summary>Malawi Kwacha.</summary>
   MWK = 454,

   /// <summary>Malaysian Ringgit.</summary>
   MYR = 458,

   /// <summary>Maldivian Rufiyaa.</summary>
   MVR = 462,

   /// <summary>Mauritius Rupee.</summary>
   MUR = 480,

   /// <summary>Mexican Peso.</summary>
   MXN = 484,

   /// <summary>Mongolian Tugrik.</summary>
   MNT = 496,

   /// <summary>Moldovan Leu.</summary>
   MDL = 498,

   /// <summary>Moroccan Dirham.</summary>
   MAD = 504,

   /// <summary>Rial Omani (3 minor unit digits).</summary>
   OMR = 512,

   /// <summary>Namibia Dollar.</summary>
   NAD = 516,

   /// <summary>Nepalese Rupee.</summary>
   NPR = 524,

   /// <summary>Caribbean Guilder.</summary>
   XCG = 532,

   /// <summary>Aruban Florin.</summary>
   AWG = 533,

   /// <summary>Vanuatu Vatu (0 minor unit digits).</summary>
   VUV = 548,

   /// <summary>New Zealand Dollar.</summary>
   NZD = 554,

   /// <summary>Nicaraguan Cordoba Oro.</summary>
   NIO = 558,

   /// <summary>Nigerian Naira.</summary>
   NGN = 566,

   /// <summary>Norwegian Krone.</summary>
   NOK = 578,

   /// <summary>Pakistan Rupee.</summary>
   PKR = 586,

   /// <summary>Panamanian Balboa.</summary>
   PAB = 590,

   /// <summary>Papua New Guinea Kina.</summary>
   PGK = 598,

   /// <summary>Paraguayan Guarani (0 minor unit digits).</summary>
   PYG = 600,

   /// <summary>Peruvian Sol.</summary>
   PEN = 604,

   /// <summary>Philippine Peso.</summary>
   PHP = 608,

   /// <summary>Qatari Rial.</summary>
   QAR = 634,

   /// <summary>Russian Ruble.</summary>
   RUB = 643,

   /// <summary>Rwanda Franc (0 minor unit digits).</summary>
   RWF = 646,

   /// <summary>Saint Helena Pound.</summary>
   SHP = 654,

   /// <summary>Saudi Riyal.</summary>
   SAR = 682,

   /// <summary>Seychelles Rupee.</summary>
   SCR = 690,

   /// <summary>Singapore Dollar.</summary>
   SGD = 702,

   /// <summary>Vietnamese Dong (0 minor unit digits).</summary>
   VND = 704,

   /// <summary>Somali Shilling.</summary>
   SOS = 706,

   /// <summary>South African Rand.</summary>
   ZAR = 710,

   /// <summary>South Sudanese Pound.</summary>
   SSP = 728,

   /// <summary>Eswatini Lilangeni.</summary>
   SZL = 748,

   /// <summary>Swedish Krona.</summary>
   SEK = 752,

   /// <summary>Swiss Franc.</summary>
   CHF = 756,

   /// <summary>Syrian Pound.</summary>
   SYP = 760,

   /// <summary>Thai Baht.</summary>
   THB = 764,

   /// <summary>Tongan Paanga.</summary>
   TOP = 776,

   /// <summary>Trinidad and Tobago Dollar.</summary>
   TTD = 780,

   /// <summary>UAE Dirham.</summary>
   AED = 784,

   /// <summary>Tunisian Dinar (3 minor unit digits).</summary>
   TND = 788,

   /// <summary>Uganda Shilling (0 minor unit digits).</summary>
   UGX = 800,

   /// <summary>Macedonian Denar.</summary>
   MKD = 807,

   /// <summary>Egyptian Pound.</summary>
   EGP = 818,

   /// <summary>Pound Sterling.</summary>
   GBP = 826,

   /// <summary>Tanzanian Shilling.</summary>
   TZS = 834,

   /// <summary>US Dollar.</summary>
   USD = 840,

   /// <summary>Peso Uruguayo.</summary>
   UYU = 858,

   /// <summary>Uzbekistan Sum.</summary>
   UZS = 860,

   /// <summary>Samoan Tala.</summary>
   WST = 882,

   /// <summary>Yemeni Rial.</summary>
   YER = 886,

   /// <summary>New Taiwan Dollar.</summary>
   TWD = 901,

   /// <summary>Zimbabwe Gold.</summary>
   ZWG = 924,

   /// <summary>Sierra Leonean Leone.</summary>
   SLE = 925,

   /// <summary>Venezuelan Bolivar Digital.</summary>
   VED = 926,

   /// <summary>Unidad Previsional (4 minor unit digits).</summary>
   UYW = 927,

   /// <summary>Venezuelan Bolivar Soberano.</summary>
   VES = 928,

   /// <summary>Mauritanian Ouguiya.</summary>
   MRU = 929,

   /// <summary>Sao Tome and Principe Dobra.</summary>
   STN = 930,

   /// <summary>Belarusian Ruble.</summary>
   BYN = 933,

   /// <summary>Turkmenistan New Manat.</summary>
   TMT = 934,

   /// <summary>Ghana Cedi.</summary>
   GHS = 936,

   /// <summary>Sudanese Pound.</summary>
   SDG = 938,

   /// <summary>Serbian Dinar.</summary>
   RSD = 941,

   /// <summary>Mozambique Metical.</summary>
   MZN = 943,

   /// <summary>Azerbaijan Manat.</summary>
   AZN = 944,

   /// <summary>Romanian Leu.</summary>
   RON = 946,

   /// <summary>Turkish Lira.</summary>
   TRY = 949,

   /// <summary>CFA Franc BEAC (0 minor unit digits).</summary>
   XAF = 950,

   /// <summary>East Caribbean Dollar.</summary>
   XCD = 951,

   /// <summary>CFA Franc BCEAO (0 minor unit digits).</summary>
   XOF = 952,

   /// <summary>CFP Franc (0 minor unit digits).</summary>
   XPF = 953,

   /// <summary>Gold (pseudo-currency).</summary>
   XAU = 959,

   /// <summary>SDR (Special Drawing Right, pseudo-currency).</summary>
   XDR = 960,

   /// <summary>Silver (pseudo-currency).</summary>
   XAG = 961,

   /// <summary>Platinum (pseudo-currency).</summary>
   XPT = 962,

   /// <summary>Testing currency code.</summary>
   XTS = 963,

   /// <summary>Palladium (pseudo-currency).</summary>
   XPD = 964,

   /// <summary>Zambian Kwacha.</summary>
   ZMW = 967,

   /// <summary>Surinam Dollar.</summary>
   SRD = 968,

   /// <summary>Malagasy Ariary.</summary>
   MGA = 969,

   /// <summary>Afghan Afghani.</summary>
   AFN = 971,

   /// <summary>Tajikistani Somoni.</summary>
   TJS = 972,

   /// <summary>Angolan Kwanza.</summary>
   AOA = 973,

   /// <summary>Bulgarian Lev.</summary>
   BGN = 975,

   /// <summary>Congolese Franc.</summary>
   CDF = 976,

   /// <summary>Bosnia and Herzegovina Convertible Mark.</summary>
   BAM = 977,

   /// <summary>Euro.</summary>
   EUR = 978,

   /// <summary>Ukrainian Hryvnia.</summary>
   UAH = 980,

   /// <summary>Georgian Lari.</summary>
   GEL = 981,

   /// <summary>Polish Zloty.</summary>
   PLN = 985,

   /// <summary>Brazilian Real.</summary>
   BRL = 986,

   /// <summary>Unidad de Fomento (4 minor unit digits).</summary>
   CLF = 990,

   /// <summary>No currency involved (ISO 4217 code XXX).</summary>
   XXX = 999
}
