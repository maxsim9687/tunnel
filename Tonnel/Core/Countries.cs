namespace Tonnel.Core;

/// <summary>Страна сервера по его названию: флаг-эмодзи, название города или страны, код.</summary>
public static class Countries
{
    public sealed record Info(string Code, string Name, double Lon, double Lat, string[] Words);

    public static readonly Info[] All =
    {
        new("NL", "Нидерланды", 4.9, 52.37, new[] { "netherlands", "amsterdam", "holland", "нидерланд", "амстердам", "голланд" }),
        new("DE", "Германия", 8.68, 50.11, new[] { "germany", "frankfurt", "berlin", "falkenstein", "nuremberg", "герман", "франкфурт", "берлин" }),
        new("FI", "Финляндия", 24.94, 60.17, new[] { "finland", "helsinki", "финлянд", "хельсинки" }),
        new("PL", "Польша", 21.01, 52.23, new[] { "poland", "warsaw", "польш", "варшав" }),
        new("US", "США", -74.0, 40.71, new[] { "united states", "usa", "america", "new york", "los angeles", "сша", "америк", "нью-йорк" }),
        new("CA", "Канада", -79.38, 43.65, new[] { "canada", "toronto", "канад", "торонто" }),
        new("GB", "Великобритания", -0.12, 51.5, new[] { "united kingdom", "britain", "england", "london", "великобритан", "англи", "лондон" }),
        new("FR", "Франция", 2.35, 48.85, new[] { "france", "paris", "франци", "париж" }),
        new("SE", "Швеция", 18.07, 59.33, new[] { "sweden", "stockholm", "швеци", "стокгольм" }),
        new("NO", "Норвегия", 10.75, 59.91, new[] { "norway", "oslo", "норвеги", "осло" }),
        new("DK", "Дания", 12.57, 55.68, new[] { "denmark", "copenhagen", "дания", "копенгаген" }),
        new("EE", "Эстония", 24.75, 59.44, new[] { "estonia", "tallinn", "эстони", "таллин" }),
        new("LV", "Латвия", 24.1, 56.95, new[] { "latvia", "riga", "латви", "рига" }),
        new("LT", "Литва", 25.28, 54.69, new[] { "lithuania", "vilnius", "литв", "вильнюс" }),
        new("CH", "Швейцария", 8.54, 47.37, new[] { "switzerland", "zurich", "швейцар", "цюрих" }),
        new("AT", "Австрия", 16.37, 48.2, new[] { "austria", "vienna", "австри", "вена" }),
        new("CZ", "Чехия", 14.42, 50.08, new[] { "czech", "prague", "чехи", "праг" }),
        new("IT", "Италия", 12.5, 41.9, new[] { "italy", "milan", "итали", "милан" }),
        new("ES", "Испания", -3.7, 40.42, new[] { "spain", "madrid", "испани", "мадрид" }),
        new("IE", "Ирландия", -6.26, 53.35, new[] { "ireland", "dublin", "ирланди", "дублин" }),
        new("BG", "Болгария", 23.32, 42.7, new[] { "bulgaria", "sofia", "болгари", "софия" }),
        new("RO", "Румыния", 26.1, 44.43, new[] { "romania", "bucharest", "румыни", "бухарест" }),
        new("HU", "Венгрия", 19.04, 47.5, new[] { "hungary", "budapest", "венгри", "будапешт" }),
        new("RS", "Сербия", 20.46, 44.79, new[] { "serbia", "belgrade", "серби", "белград" }),
        new("MD", "Молдова", 28.86, 47.01, new[] { "moldova", "chisinau", "молдов", "кишин" }),
        new("TR", "Турция", 28.98, 41.0, new[] { "turkey", "turkiye", "istanbul", "турци", "стамбул" }),
        new("CY", "Кипр", 33.38, 35.17, new[] { "cyprus", "кипр" }),
        new("IL", "Израиль", 34.78, 32.08, new[] { "israel", "tel aviv", "израил" }),
        new("AE", "ОАЭ", 55.27, 25.2, new[] { "emirates", "dubai", "uae", "оаэ", "дубай", "эмират" }),
        new("RU", "Россия", 37.62, 55.75, new[] { "russia", "moscow", "росси", "москв", "петербург" }),
        new("BY", "Беларусь", 27.56, 53.9, new[] { "belarus", "minsk", "беларус", "белорус", "минск" }),
        new("UA", "Украина", 30.52, 50.45, new[] { "ukraine", "kyiv", "kiev", "украин", "киев" }),
        new("KZ", "Казахстан", 76.89, 43.24, new[] { "kazakhstan", "almaty", "astana", "казахстан", "алматы", "астана" }),
        new("UZ", "Узбекистан", 69.24, 41.3, new[] { "uzbekistan", "tashkent", "узбекистан", "ташкент" }),
        new("KG", "Киргизия", 74.6, 42.87, new[] { "kyrgyzstan", "bishkek", "киргиз", "кыргыз", "бишкек" }),
        new("AM", "Армения", 44.51, 40.18, new[] { "armenia", "yerevan", "армени", "ереван" }),
        new("GE", "Грузия", 44.79, 41.72, new[] { "georgia", "tbilisi", "грузи", "тбилиси" }),
        new("IN", "Индия", 72.88, 19.08, new[] { "india", "mumbai", "индия", "мумбаи" }),
        new("SG", "Сингапур", 103.82, 1.35, new[] { "singapore", "сингапур" }),
        new("HK", "Гонконг", 114.17, 22.32, new[] { "hong kong", "hongkong", "гонконг" }),
        new("JP", "Япония", 139.69, 35.69, new[] { "japan", "tokyo", "osaka", "япони", "токио" }),
        new("KR", "Корея", 126.98, 37.57, new[] { "korea", "seoul", "корея", "сеул" }),
        new("TW", "Тайвань", 121.56, 25.03, new[] { "taiwan", "taipei", "тайван" }),
        new("VN", "Вьетнам", 105.85, 21.03, new[] { "vietnam", "hanoi", "вьетнам" }),
        new("TH", "Таиланд", 100.5, 13.75, new[] { "thailand", "bangkok", "таиланд", "бангкок" }),
        new("MY", "Малайзия", 101.69, 3.14, new[] { "malaysia", "kuala", "малайзи" }),
        new("ID", "Индонезия", 106.85, -6.21, new[] { "indonesia", "jakarta", "индонези" }),
        new("AU", "Австралия", 151.21, -33.87, new[] { "australia", "sydney", "австрали", "сидней" }),
        new("BR", "Бразилия", -46.63, -23.55, new[] { "brazil", "sao paulo", "бразили" }),
        new("IS", "Исландия", -21.94, 64.15, new[] { "iceland", "reykjavik", "исланди" }),
        new("AL", "Албания", 19.82, 41.33, new[] { "albania", "tirana", "албани", "тирана" }),
        new("GR", "Греция", 23.73, 37.98, new[] { "greece", "athens", "греци", "афины" }),
        new("PT", "Португалия", -9.14, 38.72, new[] { "portugal", "lisbon", "португали", "лиссабон" }),
        new("BE", "Бельгия", 4.35, 50.85, new[] { "belgium", "brussels", "бельги", "брюссель" }),
        new("LU", "Люксембург", 6.13, 49.61, new[] { "luxembourg", "люксембург" }),
        new("SK", "Словакия", 17.11, 48.15, new[] { "slovakia", "bratislava", "словаки", "братислав" }),
        new("SI", "Словения", 14.5, 46.05, new[] { "slovenia", "ljubljana", "словени" }),
        new("HR", "Хорватия", 15.98, 45.81, new[] { "croatia", "zagreb", "хорвати", "загреб" }),
        new("BA", "Босния и Герцеговина", 18.41, 43.86, new[] { "bosnia", "sarajevo", "босни" }),
        new("MK", "Северная Македония", 21.43, 42.0, new[] { "macedonia", "skopje", "македони" }),
        new("ME", "Черногория", 19.26, 42.43, new[] { "montenegro", "podgorica", "черногори" }),
        new("MT", "Мальта", 14.51, 35.9, new[] { "malta", "мальт" }),
        new("AZ", "Азербайджан", 49.87, 40.41, new[] { "azerbaijan", "baku", "азербайджан", "баку" }),
        new("TJ", "Таджикистан", 68.78, 38.56, new[] { "tajikistan", "dushanbe", "таджикистан", "душанбе" }),
        new("TM", "Туркменистан", 58.38, 37.95, new[] { "turkmenistan", "ashgabat", "туркменистан" }),
        new("MN", "Монголия", 106.9, 47.9, new[] { "mongolia", "ulaanbaatar", "монголи" }),
        new("CN", "Китай", 116.4, 39.9, new[] { "china", "beijing", "shanghai", "китай", "пекин", "шанхай" }),
        new("PH", "Филиппины", 120.98, 14.6, new[] { "philippines", "manila", "филиппин" }),
        new("PK", "Пакистан", 73.05, 33.68, new[] { "pakistan", "пакистан" }),
        new("BD", "Бангладеш", 90.41, 23.81, new[] { "bangladesh", "dhaka", "бангладеш" }),
        new("SA", "Саудовская Аравия", 46.72, 24.71, new[] { "saudi", "riyadh", "саудовск" }),
        new("QA", "Катар", 51.53, 25.29, new[] { "qatar", "doha", "катар" }),
        new("EG", "Египет", 31.24, 30.04, new[] { "egypt", "cairo", "египет", "каир" }),
        new("ZA", "ЮАР", 28.05, -26.2, new[] { "south africa", "johannesburg", "юар" }),
        new("NG", "Нигерия", 3.38, 6.52, new[] { "nigeria", "lagos", "нигери" }),
        new("KE", "Кения", 36.82, -1.29, new[] { "kenya", "nairobi", "кени" }),
        new("MX", "Мексика", -99.13, 19.43, new[] { "mexico", "мексик" }),
        new("AR", "Аргентина", -58.38, -34.6, new[] { "argentina", "buenos aires", "аргентин" }),
        new("CL", "Чили", -70.67, -33.45, new[] { "chile", "santiago", "чили" }),
        new("CO", "Колумбия", -74.07, 4.71, new[] { "colombia", "bogota", "колумби" }),
        new("NZ", "Новая Зеландия", 174.76, -36.85, new[] { "new zealand", "auckland", "зеланди" }),
    };

    static readonly Dictionary<string, Info> ByCode = All.ToDictionary(c => c.Code);

    public static Info? Get(string? code) =>
        code != null && ByCode.TryGetValue(code.ToUpperInvariant(), out var i) ? i : null;

    public static string Detect(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";

        // 1. Флаг-эмодзи: две буквы из «региональных индикаторов» U+1F1E6..U+1F1FF.
        var runes = name.EnumerateRunes().ToArray();
        for (int i = 0; i + 1 < runes.Length; i++)
        {
            int a = runes[i].Value, b = runes[i + 1].Value;
            if (a is >= 0x1F1E6 and <= 0x1F1FF && b is >= 0x1F1E6 and <= 0x1F1FF)
            {
                var code = new string(new[] { (char)('A' + a - 0x1F1E6), (char)('A' + b - 0x1F1E6) });
                if (code == "UK") code = "GB";
                return code;
            }
        }

        // 2. Название страны или города.
        var low = name.ToLowerInvariant();
        foreach (var c in All)
            foreach (var w in c.Words)
                if (low.Contains(w)) return c.Code;

        // 3. Отдельное слово из двух букв: «NL-01», «de 2».
        var tokens = low.Split(new[] { ' ', '-', '_', '|', '.', ',', '[', ']', '(', ')', '#', '/' },
            StringSplitOptions.RemoveEmptyEntries);
        foreach (var t in tokens)
        {
            if (t.Length != 2) continue;
            var up = t.ToUpperInvariant() == "UK" ? "GB" : t.ToUpperInvariant();
            if (ByCode.ContainsKey(up)) return up;
        }
        return "";
    }
}
