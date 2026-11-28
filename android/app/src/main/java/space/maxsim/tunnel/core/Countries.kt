package space.maxsim.tunnel.core

/** Страна сервера по названию: флаг-эмодзи, город или страна, код. Перенесено из Windows-версии (Countries.cs). */
object Countries {
    data class Info(val code: String, val name: String, val lon: Double, val lat: Double, val words: List<String>)

    val all = listOf(
        Info("NL", "Нидерланды", 4.9, 52.37, listOf("netherlands", "amsterdam", "holland", "нидерланд", "амстердам", "голланд")),
        Info("DE", "Германия", 8.68, 50.11, listOf("germany", "frankfurt", "berlin", "falkenstein", "nuremberg", "герман", "франкфурт", "берлин")),
        Info("FI", "Финляндия", 24.94, 60.17, listOf("finland", "helsinki", "финлянд", "хельсинки")),
        Info("PL", "Польша", 21.01, 52.23, listOf("poland", "warsaw", "польш", "варшав")),
        Info("US", "США", -74.0, 40.71, listOf("united states", "usa", "america", "new york", "los angeles", "сша", "америк", "нью-йорк")),
        Info("CA", "Канада", -79.38, 43.65, listOf("canada", "toronto", "канад", "торонто")),
        Info("GB", "Великобритания", -0.12, 51.5, listOf("united kingdom", "britain", "england", "london", "великобритан", "англи", "лондон")),
        Info("FR", "Франция", 2.35, 48.85, listOf("france", "paris", "франци", "париж")),
        Info("SE", "Швеция", 18.07, 59.33, listOf("sweden", "stockholm", "швеци", "стокгольм")),
        Info("NO", "Норвегия", 10.75, 59.91, listOf("norway", "oslo", "норвеги", "осло")),
        Info("DK", "Дания", 12.57, 55.68, listOf("denmark", "copenhagen", "дания", "копенгаген")),
        Info("EE", "Эстония", 24.75, 59.44, listOf("estonia", "tallinn", "эстони", "таллин")),
        Info("LV", "Латвия", 24.1, 56.95, listOf("latvia", "riga", "латви", "рига")),
        Info("LT", "Литва", 25.28, 54.69, listOf("lithuania", "vilnius", "литв", "вильнюс")),
        Info("CH", "Швейцария", 8.54, 47.37, listOf("switzerland", "zurich", "швейцар", "цюрих")),
        Info("AT", "Австрия", 16.37, 48.2, listOf("austria", "vienna", "австри", "вена")),
        Info("CZ", "Чехия", 14.42, 50.08, listOf("czech", "prague", "чехи", "праг")),
        Info("IT", "Италия", 12.5, 41.9, listOf("italy", "milan", "итали", "милан")),
        Info("ES", "Испания", -3.7, 40.42, listOf("spain", "madrid", "испани", "мадрид")),
        Info("IE", "Ирландия", -6.26, 53.35, listOf("ireland", "dublin", "ирланди", "дублин")),
        Info("BG", "Болгария", 23.32, 42.7, listOf("bulgaria", "sofia", "болгари", "софия")),
        Info("RO", "Румыния", 26.1, 44.43, listOf("romania", "bucharest", "румыни", "бухарест")),
        Info("HU", "Венгрия", 19.04, 47.5, listOf("hungary", "budapest", "венгри", "будапешт")),
        Info("RS", "Сербия", 20.46, 44.79, listOf("serbia", "belgrade", "серби", "белград")),
        Info("MD", "Молдова", 28.86, 47.01, listOf("moldova", "chisinau", "молдов", "кишин")),
        Info("TR", "Турция", 28.98, 41.0, listOf("turkey", "turkiye", "istanbul", "турци", "стамбул")),
        Info("CY", "Кипр", 33.38, 35.17, listOf("cyprus", "кипр")),
        Info("IL", "Израиль", 34.78, 32.08, listOf("israel", "tel aviv", "израил")),
        Info("AE", "ОАЭ", 55.27, 25.2, listOf("emirates", "dubai", "uae", "оаэ", "дубай", "эмират")),
        Info("RU", "Россия", 37.62, 55.75, listOf("russia", "moscow", "росси", "москв", "петербург")),
        Info("BY", "Беларусь", 27.56, 53.9, listOf("belarus", "minsk", "беларус", "белорус", "минск")),
        Info("UA", "Украина", 30.52, 50.45, listOf("ukraine", "kyiv", "kiev", "украин", "киев")),
        Info("KZ", "Казахстан", 76.89, 43.24, listOf("kazakhstan", "almaty", "astana", "казахстан", "алматы", "астана")),
        Info("UZ", "Узбекистан", 69.24, 41.3, listOf("uzbekistan", "tashkent", "узбекистан", "ташкент")),
        Info("KG", "Киргизия", 74.6, 42.87, listOf("kyrgyzstan", "bishkek", "киргиз", "кыргыз", "бишкек")),
        Info("AM", "Армения", 44.51, 40.18, listOf("armenia", "yerevan", "армени", "ереван")),
        Info("GE", "Грузия", 44.79, 41.72, listOf("georgia", "tbilisi", "грузи", "тбилиси")),
        Info("IN", "Индия", 72.88, 19.08, listOf("india", "mumbai", "индия", "мумбаи")),
        Info("SG", "Сингапур", 103.82, 1.35, listOf("singapore", "сингапур")),
        Info("HK", "Гонконг", 114.17, 22.32, listOf("hong kong", "hongkong", "гонконг")),
        Info("JP", "Япония", 139.69, 35.69, listOf("japan", "tokyo", "osaka", "япони", "токио")),
        Info("KR", "Корея", 126.98, 37.57, listOf("korea", "seoul", "корея", "сеул")),
        Info("TW", "Тайвань", 121.56, 25.03, listOf("taiwan", "taipei", "тайван")),
        Info("VN", "Вьетнам", 105.85, 21.03, listOf("vietnam", "hanoi", "вьетнам")),
        Info("TH", "Таиланд", 100.5, 13.75, listOf("thailand", "bangkok", "таиланд", "бангкок")),
        Info("MY", "Малайзия", 101.69, 3.14, listOf("malaysia", "kuala", "малайзи")),
        Info("ID", "Индонезия", 106.85, -6.21, listOf("indonesia", "jakarta", "индонези")),
        Info("AU", "Австралия", 151.21, -33.87, listOf("australia", "sydney", "австрали", "сидней")),
        Info("BR", "Бразилия", -46.63, -23.55, listOf("brazil", "sao paulo", "бразили")),
        Info("IS", "Исландия", -21.94, 64.15, listOf("iceland", "reykjavik", "исланди")),
        Info("AL", "Албания", 19.82, 41.33, listOf("albania", "tirana", "албани", "тирана")),
        Info("GR", "Греция", 23.73, 37.98, listOf("greece", "athens", "греци", "афины")),
        Info("PT", "Португалия", -9.14, 38.72, listOf("portugal", "lisbon", "португали", "лиссабон")),
        Info("BE", "Бельгия", 4.35, 50.85, listOf("belgium", "brussels", "бельги", "брюссель")),
        Info("LU", "Люксембург", 6.13, 49.61, listOf("luxembourg", "люксембург")),
        Info("SK", "Словакия", 17.11, 48.15, listOf("slovakia", "bratislava", "словаки", "братислав")),
        Info("SI", "Словения", 14.5, 46.05, listOf("slovenia", "ljubljana", "словени")),
        Info("HR", "Хорватия", 15.98, 45.81, listOf("croatia", "zagreb", "хорвати", "загреб")),
        Info("BA", "Босния и Герцеговина", 18.41, 43.86, listOf("bosnia", "sarajevo", "босни")),
        Info("MK", "Северная Македония", 21.43, 42.0, listOf("macedonia", "skopje", "македони")),
        Info("ME", "Черногория", 19.26, 42.43, listOf("montenegro", "podgorica", "черногори")),
        Info("MT", "Мальта", 14.51, 35.9, listOf("malta", "мальт")),
        Info("AZ", "Азербайджан", 49.87, 40.41, listOf("azerbaijan", "baku", "азербайджан", "баку")),
        Info("TJ", "Таджикистан", 68.78, 38.56, listOf("tajikistan", "dushanbe", "таджикистан", "душанбе")),
        Info("TM", "Туркменистан", 58.38, 37.95, listOf("turkmenistan", "ashgabat", "туркменистан")),
        Info("MN", "Монголия", 106.9, 47.9, listOf("mongolia", "ulaanbaatar", "монголи")),
        Info("CN", "Китай", 116.4, 39.9, listOf("china", "beijing", "shanghai", "китай", "пекин", "шанхай")),
        Info("PH", "Филиппины", 120.98, 14.6, listOf("philippines", "manila", "филиппин")),
        Info("PK", "Пакистан", 73.05, 33.68, listOf("pakistan", "пакистан")),
        Info("BD", "Бангладеш", 90.41, 23.81, listOf("bangladesh", "dhaka", "бангладеш")),
        Info("SA", "Саудовская Аравия", 46.72, 24.71, listOf("saudi", "riyadh", "саудовск")),
        Info("QA", "Катар", 51.53, 25.29, listOf("qatar", "doha", "катар")),
        Info("EG", "Египет", 31.24, 30.04, listOf("egypt", "cairo", "египет", "каир")),
        Info("ZA", "ЮАР", 28.05, -26.2, listOf("south africa", "johannesburg", "юар")),
        Info("NG", "Нигерия", 3.38, 6.52, listOf("nigeria", "lagos", "нигери")),
        Info("KE", "Кения", 36.82, -1.29, listOf("kenya", "nairobi", "кени")),
        Info("MX", "Мексика", -99.13, 19.43, listOf("mexico", "мексик")),
        Info("AR", "Аргентина", -58.38, -34.6, listOf("argentina", "buenos aires", "аргентин")),
        Info("CL", "Чили", -70.67, -33.45, listOf("chile", "santiago", "чили")),
        Info("CO", "Колумбия", -74.07, 4.71, listOf("colombia", "bogota", "колумби")),
        Info("NZ", "Новая Зеландия", 174.76, -36.85, listOf("new zealand", "auckland", "зеланди")),
    )

    private val byCode = all.associateBy { it.code }

    fun get(code: String?): Info? = code?.let { byCode[it.uppercase()] }

    fun detect(name: String): String {
        if (name.isBlank()) return ""
        // 1. Флаг-эмодзи: две буквы из «региональных индикаторов».
        val cps = name.codePoints().toArray()
        for (i in 0 until cps.size - 1) {
            val a = cps[i]; val b = cps[i + 1]
            if (a in 0x1F1E6..0x1F1FF && b in 0x1F1E6..0x1F1FF) {
                val code = "" + ('A' + (a - 0x1F1E6)) + ('A' + (b - 0x1F1E6))
                return if (code == "UK") "GB" else code
            }
        }
        // 2. Название страны или города.
        val low = name.lowercase()
        for (c in all) for (w in c.words) if (low.contains(w)) return c.code
        // 3. Отдельное слово из двух букв: «NL-01», «de 2».
        for (t in low.split(' ', '-', '_', '|', '.', ',', '[', ']', '(', ')', '#', '/').filter { it.isNotEmpty() }) {
            if (t.length != 2) continue
            val up = if (t.uppercase() == "UK") "GB" else t.uppercase()
            if (byCode.containsKey(up)) return up
        }
        return ""
    }
}