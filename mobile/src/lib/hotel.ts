/** Nationalities for the hotel's guest register: Nepal, its neighbours and the most common visitors first. Plain names, because Intl.DisplayNames is missing on some phones. */
export const COUNTRIES: [string, string][] = ('NP Nepal|IN India|CN China|BD Bangladesh|BT Bhutan|LK Sri Lanka|PK Pakistan|US United States|GB United Kingdom|AU Australia|DE Germany|FR France|JP Japan|KR South Korea|AF Afghanistan|AL Albania|AM Armenia|'
  + 'AR Argentina|AT Austria|AZ Azerbaijan|BA Bosnia and Herzegovina|BE Belgium|BG Bulgaria|BH Bahrain|BO Bolivia|BR Brazil|BY Belarus|CA Canada|CH Switzerland|CL Chile|CO Colombia|CR Costa Rica|CU Cuba|CY Cyprus|CZ Czechia|DK Denmark|DZ Algeria|'
  + 'EC Ecuador|EE Estonia|EG Egypt|ES Spain|ET Ethiopia|FI Finland|GE Georgia|GH Ghana|GR Greece|GT Guatemala|HK Hong Kong|HN Honduras|HR Croatia|HU Hungary|ID Indonesia|IE Ireland|IL Israel|IQ Iraq|IR Iran|IS Iceland|IT Italy|JM Jamaica|JO Jordan|'
  + 'KE Kenya|KG Kyrgyzstan|KH Cambodia|KW Kuwait|KZ Kazakhstan|LA Laos|LB Lebanon|LT Lithuania|LU Luxembourg|LV Latvia|LY Libya|MA Morocco|MD Moldova|ME Montenegro|MK North Macedonia|MM Myanmar|MN Mongolia|MO Macao|MT Malta|MU Mauritius|MV Maldives|'
  + 'MX Mexico|MY Malaysia|NG Nigeria|NL Netherlands|NO Norway|NZ New Zealand|OM Oman|PA Panama|PE Peru|PH Philippines|PL Poland|PS Palestine|PT Portugal|PY Paraguay|QA Qatar|RO Romania|RS Serbia|RU Russia|RW Rwanda|SA Saudi Arabia|SD Sudan|'
  + 'SE Sweden|SG Singapore|SI Slovenia|SK Slovakia|SN Senegal|SY Syria|TH Thailand|TJ Tajikistan|TL Timor-Leste|TM Turkmenistan|TN Tunisia|TR Türkiye|TW Taiwan|TZ Tanzania|UA Ukraine|UG Uganda|UY Uruguay|UZ Uzbekistan|VE Venezuela|VN Vietnam|'
  + 'YE Yemen|ZA South Africa|ZM Zambia|ZW Zimbabwe').split('|').map(x => [x.slice(0, 2), x.slice(3)]);
export const guests = (t: (key: string, gaps?: Record<string, string | number>) => string, n: number) => n === 1 ? t('1 guest') : t('{n} guests', { n });

/** What each meal plan is called on screen. */
export const MEALS: Record<string, string> = { None: 'Room only', Breakfast: 'Breakfast', HalfBoard: 'Half board', FullBoard: 'Full board' };
export const countryName = (code: string) => COUNTRIES.find(c => c[0] === code)?.[1] ?? code;
/** The first few countries whose name holds the words, or the common ones when nothing is typed. */
export const findCountries = (words: string, max = 7) => {
  const w = words.trim().toLowerCase();
  return (w ? COUNTRIES.filter(c => c[1].toLowerCase().includes(w)) : COUNTRIES).slice(0, max);
};
/** Plain dates (2026-12-22), never through the phone's time zone, which could shift them by a day. */
export const addDays = (d: string, n: number) => new Date(Date.parse(`${d}T00:00:00Z`) + n * 86_400_000).toISOString().slice(0, 10);
