/**
 * The app's words in Nepali and Hindi, keyed by the English text.
 * Each entry is [Nepali, Hindi]. {name}-style gaps are filled in by t(), so keep them in every language.
 * The translations are a first draft: have a native speaker at an outlet read them before launch.
 * strings.test.ts fails when a t('...') in the app has no entry here.
 */
export type Lang = 'en' | 'ne' | 'hi';
export type Vars = Record<string, string | number>;

export const LANGS: { code: Lang; label: string; english: string }[] = [
  { code: 'en', label: 'EN', english: 'English' },
  { code: 'ne', label: 'नेपाली', english: 'Nepali' },
  { code: 'hi', label: 'हिन्दी', english: 'Hindi' },
];

/** Keys the app passes to t() through a variable (kitchen columns, order types, statuses, tax notes, payment methods). */
export const DYNAMIC_KEYS = [
  'New', 'Start', 'Preparing', 'Ready', 'Ready to serve', 'Served',
  'Dine in', 'Takeaway', 'Delivery',
  'new', 'preparing', 'ready', 'served', 'cancelled', 'waiting',
  'Includes 5% GST of {amount}', 'Includes 13% VAT of {amount}. No service charge.',
  'Cash', 'Card',
];

const T: Record<string, [string, string]> = {
  // Tabs and header
  'POS': ['बिक्री', 'बिक्री'],
  'Tables': ['टेबल', 'टेबल'],
  'Orders': ['अर्डरहरू', 'ऑर्डर'],
  'Kitchen': ['भान्सा', 'किचन'],
  'Stock': ['स्टक', 'स्टॉक'],
  'Rota': ['सिफ्ट', 'शिफ्ट'],
  'Sales': ['बिक्री विवरण', 'बिक्री रिपोर्ट'],
  'Printer': ['प्रिन्टर', 'प्रिंटर'],
  'Staff': ['कर्मचारी', 'स्टाफ'],
  'Password': ['पासवर्ड', 'पासवर्ड'],
  'Sign out': ['बाहिर निस्कनुहोस्', 'साइन आउट'],
  "Can't reach the server.": ['सर्भरसँग जोडिन सकिएन।', 'सर्वर से जुड़ नहीं पाए।'],
  'Try again': ['फेरि प्रयास गर्नुहोस्', 'फिर से कोशिश करें'],
  'Change password': ['पासवर्ड बदल्नुहोस्', 'पासवर्ड बदलें'],
  'Close': ['बन्द गर्नुहोस्', 'बंद करें'],
  'Other phones signed in as you will be signed out.': ['तपाईंको नामबाट खोलिएका अरू फोनहरूबाट लगआउट हुनेछ।', 'आपके नाम से खुले बाकी फ़ोन साइन आउट हो जाएँगे।'],

  // Sign in and passwords
  'Franchise manager': ['फ्रेन्चाइज म्यानेजर', 'फ्रैंचाइज़ मैनेजर'],
  'Sign in': ['साइन इन', 'साइन इन'],
  'Signing in…': ['साइन इन हुँदैछ…', 'साइन इन हो रहा है…'],
  'Username': ['प्रयोगकर्ता नाम', 'यूज़रनेम'],
  'Forgot password?': ['पासवर्ड बिर्सनुभयो?', 'पासवर्ड भूल गए?'],
  'Reset password': ['पासवर्ड रिसेट', 'पासवर्ड रीसेट'],
  'Ask your manager (or head office, if you are a manager) for a reset code. It works once, for 30 minutes.': [
    'आफ्नो म्यानेजरसँग (तपाईं म्यानेजर हो भने मुख्य कार्यालयसँग) रिसेट कोड माग्नुहोस्। यो एक पटक, 30 मिनेटसम्म मात्र चल्छ।',
    'अपने मैनेजर से (अगर आप मैनेजर हैं तो हेड ऑफ़िस से) रीसेट कोड माँगें। यह एक बार, 30 मिनट तक ही चलता है।'],
  '8-digit code': ['8 अङ्कको कोड', '8 अंकों का कोड'],
  'Current password': ['हालको पासवर्ड', 'मौजूदा पासवर्ड'],
  'New password (8 or more characters)': ['नयाँ पासवर्ड (8 वा बढी अक्षर)', 'नया पासवर्ड (8 या ज़्यादा अक्षर)'],
  'New password again': ['नयाँ पासवर्ड फेरि', 'नया पासवर्ड दोबारा'],
  "The new passwords don't match.": ['नयाँ पासवर्डहरू मिलेनन्।', 'नए पासवर्ड मेल नहीं खाते।'],
  'Saving…': ['सेभ हुँदैछ…', 'सेव हो रहा है…'],
  'Save new password': ['नयाँ पासवर्ड सेभ गर्नुहोस्', 'नया पासवर्ड सेव करें'],
  'Set new password': ['नयाँ पासवर्ड राख्नुहोस्', 'नया पासवर्ड सेट करें'],
  'Back to sign in': ['साइन इनमा फर्कनुहोस्', 'साइन इन पर वापस जाएँ'],
  'Choose your own password': ['आफ्नै पासवर्ड छान्नुहोस्', 'अपना पासवर्ड चुनें'],
  'Hi {name}. Your password was set by someone else, so pick a new one only you know.': [
    'नमस्ते {name}। तपाईंको पासवर्ड अरू कसैले राखेको हो, त्यसैले आफूले मात्र जानेको नयाँ पासवर्ड छान्नुहोस्।',
    'नमस्ते {name}। आपका पासवर्ड किसी और ने रखा था, इसलिए ऐसा नया पासवर्ड चुनें जो सिर्फ़ आप जानते हों।'],

  // Kitchen
  'Live: new orders appear automatically': ['लाइभ: नयाँ अर्डर आफैँ देखिन्छन्', 'लाइव: नए ऑर्डर अपने-आप दिखते हैं'],
  'Not live. Pull the latest with Refresh.': ['लाइभ छैन। ताजा अर्डरका लागि रिफ्रेस थिच्नुहोस्।', 'लाइव नहीं है। नए ऑर्डर के लिए रिफ़्रेश दबाएँ।'],
  'Refresh': ['रिफ्रेस', 'रिफ़्रेश'],
  'No tickets.': ['कुनै टिकट छैन।', 'कोई टिकट नहीं।'],
  'New': ['नयाँ', 'नए'],
  'Start': ['सुरु गर्नुहोस्', 'शुरू करें'],
  'Preparing': ['पाक्दै', 'बन रहे हैं'],
  'Ready': ['तयार', 'तैयार'],
  'Ready to serve': ['पस्कन तयार', 'परोसने को तैयार'],
  'Served': ['पस्कियो', 'परोस दिया'],
  '{n} min': ['{n} मिनेट', '{n} मिनट'],
  'Table {name}': ['टेबल {name}', 'टेबल {name}'],
  'Dine in': ['यहीँ खाने', 'यहीं खाना'],
  'Takeaway': ['लैजाने', 'पैक करके'],
  'Delivery': ['डेलिभरी', 'डिलीवरी'],

  // POS
  'New order': ['नयाँ अर्डर', 'नया ऑर्डर'],
  "Adding a round to table {name}. It goes to the kitchen now and is paid on the table's bill.": [
    'टेबल {name} मा थप अर्डर। यो अहिले भान्सामा जान्छ र टेबलको बिलमा तिरिन्छ।',
    'टेबल {name} में नया राउंड। यह अभी किचन जाएगा और टेबल के बिल में चुकाया जाएगा।'],
  'Back to a counter order': ['काउन्टर अर्डरमा फर्कनुहोस्', 'काउंटर ऑर्डर पर वापस'],
  'Print receipt for #{n}': ['#{n} को रसिद छाप्नुहोस्', '#{n} की रसीद प्रिंट करें'],
  'Tax invoice for #{n}': ['#{n} को कर बीजक', '#{n} का टैक्स इनवॉइस'],
  'prints every order': ['हरेक अर्डर छाप्छ', 'हर ऑर्डर प्रिंट करता है'],
  'No receipt printer · set one up': ['रसिद प्रिन्टर छैन · जोड्नुहोस्', 'रसीद प्रिंटर नहीं · जोड़ें'],
  'Not sold here': ['यहाँ बिक्री हुँदैन', 'यहाँ नहीं बिकता'],
  'Current order': ['हालको अर्डर', 'मौजूदा ऑर्डर'],
  'Our delivery': ['हाम्रो डेलिभरी', 'हमारी डिलीवरी'],
  '{app} order number': ['{app} अर्डर नम्बर', '{app} ऑर्डर नंबर'],
  'Tap items to add them.': ['थप्न परिकारमा थिच्नुहोस्।', 'जोड़ने के लिए आइटम पर टैप करें।'],
  'Total': ['जम्मा', 'कुल'],
  'Includes 5% GST of {amount}': ['{amount} को 5% GST सहित', '{amount} का 5% GST शामिल'],
  'Includes 13% VAT of {amount}. No service charge.': ['{amount} को 13% भ्याट सहित। सेवा शुल्क छैन।', '{amount} का 13% VAT शामिल। कोई सर्विस चार्ज नहीं।'],
  'Paid through {app}.': ['{app} बाट भुक्तानी भइसक्यो।', '{app} से भुगतान हो चुका है।'],
  '{app} pays the GST on this order.': ['यो अर्डरको GST {app} ले तिर्छ।', 'इस ऑर्डर का GST {app} भरता है।'],
  'Payment': ['भुक्तानी', 'भुगतान'],
  'Cash': ['नगद', 'नकद'],
  'Card': ['कार्ड', 'कार्ड'],
  'Offline: cash and card only.': ['अफलाइन: नगद र कार्ड मात्र।', 'ऑफ़लाइन: सिर्फ़ नकद और कार्ड।'],
  'Clear': ['खाली गर्नुहोस्', 'खाली करें'],
  'Sending…': ['पठाउँदै…', 'भेज रहे हैं…'],
  'Send round to kitchen': ['थप अर्डर भान्सामा पठाउनुहोस्', 'राउंड किचन भेजें'],
  'Send {app} order to kitchen': ['{app} अर्डर भान्सामा पठाउनुहोस्', '{app} ऑर्डर किचन भेजें'],
  'Send to kitchen': ['भान्सामा पठाउनुहोस्', 'किचन भेजें'],
  'Take payment by {method}': ['{method} बाट भुक्तानी लिनुहोस्', '{method} से भुगतान लें'],
  'Round for table {name} sent to the kitchen.': ['टेबल {name} को अर्डर भान्सामा पठाइयो।', 'टेबल {name} का राउंड किचन भेज दिया।'],
  'Round for table {name} saved on this phone. It goes to the kitchen when the connection is back.': [
    'टेबल {name} को अर्डर यो फोनमा सेभ भयो। इन्टरनेट फर्केपछि भान्सामा जान्छ।',
    'टेबल {name} का राउंड इस फ़ोन में सेव हुआ। इंटरनेट लौटने पर किचन जाएगा।'],
  'Order #{n} sent to the kitchen · {amount} by {method}': ['अर्डर #{n} भान्सामा पठाइयो · {amount} {method} बाट', 'ऑर्डर #{n} किचन भेजा · {amount} {method} से'],
  '{n} points earned': ['{n} अंक कमाइयो', '{n} पॉइंट मिले'],
  'Saved on this phone. It goes to the kitchen as soon as the connection is back.': [
    'यो फोनमा सेभ भयो। इन्टरनेट फर्कनेबित्तिकै भान्सामा जान्छ।',
    'इस फ़ोन में सेव हुआ। इंटरनेट लौटते ही किचन जाएगा।'],
  'Order not saved': ['अर्डर सेभ भएन', 'ऑर्डर सेव नहीं हुआ'],
  'Receipt not printed': ['रसिद छापिएन', 'रसीद प्रिंट नहीं हुई'],
  'Not printed': ['छापिएन', 'प्रिंट नहीं हुआ'],
  'Order #{n} cancelled.': ['अर्डर #{n} रद्द भयो।', 'ऑर्डर #{n} रद्द हुआ।'],
  'Order #{n} paid by {method} and sent to the kitchen · {amount}': ['अर्डर #{n} {method} बाट तिरियो र भान्सामा पठाइयो · {amount}', 'ऑर्डर #{n} का {method} से भुगतान हुआ और किचन भेजा · {amount}'],
  '1 order waiting to send': ['1 अर्डर पठाउन बाँकी', '1 ऑर्डर भेजना बाकी'],
  '{n} orders waiting to send': ['{n} अर्डर पठाउन बाँकी', '{n} ऑर्डर भेजने बाकी'],
  'offline': ['अफलाइन', 'ऑफ़लाइन'],
  'Orders that need attention': ['ध्यान दिनुपर्ने अर्डरहरू', 'ध्यान देने वाले ऑर्डर'],
  'Discard': ['हटाउनुहोस्', 'हटाएँ'],
  'Send now': ['अहिले पठाउनुहोस्', 'अभी भेजें'],

  // Offers and loyalty
  'Offer': ['छुट', 'ऑफ़र'],
  'manager': ['म्यानेजर', 'मैनेजर'],
  '{name} needs a bill of {amount}.': ['{name} का लागि कम्तीमा {amount} को बिल चाहिन्छ।', '{name} के लिए कम से कम {amount} का बिल चाहिए।'],
  'Loyalty member': ['लोयल्टी सदस्य', 'लॉयल्टी मेंबर'],
  'Mobile number': ['मोबाइल नम्बर', 'मोबाइल नंबर'],
  'Find': ['खोज्नुहोस्', 'खोजें'],
  'Member': ['सदस्य', 'मेंबर'],
  '{points} points · {visits} visits': ['{points} अंक · {visits} पटक आएका', '{points} पॉइंट · {visits} बार आए'],
  'Using {n} points ({amount} off)': ['{n} अंक प्रयोग ({amount} छुट)', '{n} पॉइंट इस्तेमाल ({amount} की छूट)'],
  'Use points': ['अंक प्रयोग गर्नुहोस्', 'पॉइंट इस्तेमाल करें'],
  'The bill is too small to use {n} points.': ['{n} अंक प्रयोग गर्न बिल सानो भयो।', '{n} पॉइंट इस्तेमाल करने के लिए बिल छोटा है।'],
  'New member. They join with this order and start earning points.': ['नयाँ सदस्य। यही अर्डरबाट सदस्य बनेर अंक कमाउन थाल्नुहुन्छ।', 'नए मेंबर। इसी ऑर्डर से जुड़कर पॉइंट कमाना शुरू करेंगे।'],
  'Name (optional)': ['नाम (चाहे मात्र)', 'नाम (ज़रूरी नहीं)'],
  'Discount {amount}': ['छुट {amount}', 'छूट {amount}'],

  // Tables
  '{busy} of {all} tables have guests.': ['{all} मध्ये {busy} टेबलमा पाहुना छन्।', '{all} में से {busy} टेबल पर मेहमान हैं।'],
  '{n} guests': ['{n} जना', '{n} मेहमान'],
  'free': ['खाली', 'खाली'],
  'billing': ['बिल बन्दै', 'बिल बन रहा है'],
  'Free · {n} seats': ['खाली · {n} सिट', 'खाली · {n} सीट'],
  'Table not opened': ['टेबल खोलिएन', 'टेबल नहीं खुली'],
  'Seat guests at {name}': ['{name} मा पाहुना बसाउनुहोस्', '{name} पर मेहमान बिठाएँ'],
  'How many guests?': ['कति जना पाहुना?', 'कितने मेहमान?'],
  'More than the {n} seats at this table.': ['यो टेबलका {n} सिटभन्दा बढी।', 'इस टेबल की {n} सीटों से ज़्यादा।'],
  'Opening…': ['खोल्दै…', 'खोल रहे हैं…'],
  'Open table': ['टेबल खोल्नुहोस्', 'टेबल खोलें'],
  'Table not loaded': ['टेबल खुलेन', 'टेबल लोड नहीं हुई'],
  'Table': ['टेबल', 'टेबल'],
  'Loading…': ['लोड हुँदैछ…', 'लोड हो रहा है…'],
  'Not done': ['भएन', 'नहीं हुआ'],
  'Cancel round #{n}?': ['अर्डर #{n} रद्द गर्ने?', 'राउंड #{n} रद्द करें?'],
  'Its items come off the bill and go back into stock.': ['यसका परिकार बिलबाट हट्छन् र स्टकमा फर्कन्छन्।', 'इसके आइटम बिल से हटकर स्टॉक में वापस जाएँगे।'],
  'Keep': ['राख्नुहोस्', 'रहने दें'],
  'Cancel round': ['अर्डर रद्द गर्नुहोस्', 'राउंड रद्द करें'],
  'Not cancelled': ['रद्द भएन', 'रद्द नहीं हुआ'],
  'Close without billing?': ['बिल नबनाई बन्द गर्ने?', 'बिना बिल बंद करें?'],
  'Free this table?': ['यो टेबल खाली गर्ने?', 'यह टेबल खाली करें?'],
  'Items not yet billed are written off. Use this only when guests left without paying.': [
    'बिल नबनेका परिकार घाटामा लेखिन्छन्। पाहुना नतिरी गएमा मात्र यो प्रयोग गर्नुहोस्।',
    'जिनका बिल नहीं बना वे आइटम नुकसान में लिखे जाएँगे। इसे तभी चुनें जब मेहमान बिना चुकाए चले गए हों।'],
  'Nothing is left to pay on it.': ['यसमा तिर्न केही बाँकी छैन।', 'इस पर कुछ भी चुकाना बाकी नहीं है।'],
  'Keep open': ['खुला राख्नुहोस्', 'खुली रहने दें'],
  'Paid and closed.': ['तिरियो र बन्द भयो।', 'भुगतान हुआ और बंद।'],
  'Closed without a bill.': ['बिल बिना बन्द भयो।', 'बिना बिल बंद हुआ।'],
  'Add a round': ['थप अर्डर', 'नया राउंड'],
  'Move': ['सार्नुहोस्', 'बदलें'],
  'Guests': ['पाहुना', 'मेहमान'],
  'No free tables.': ['कुनै टेबल खाली छैन।', 'कोई टेबल खाली नहीं।'],
  'To {name}': ['{name} मा', '{name} पर'],
  'Rounds': ['अर्डरहरू', 'राउंड'],
  'Nothing ordered yet.': ['अहिलेसम्म केही अर्डर भएको छैन।', 'अभी तक कुछ ऑर्डर नहीं हुआ।'],
  'new': ['नयाँ', 'नया'],
  'preparing': ['पाक्दै', 'बन रहा है'],
  'ready': ['तयार', 'तैयार'],
  'served': ['पस्कियो', 'परोसा गया'],
  'cancelled': ['रद्द', 'रद्द'],
  'waiting': ['पर्खँदै', 'इंतज़ार में'],
  'Cancel': ['रद्द गर्नुहोस्', 'रद्द करें'],
  'To pay': ['तिर्न बाँकी', 'चुकाना बाकी'],
  'Take the bill': ['बिल बनाउनुहोस्', 'बिल बनाएँ'],
  'Bills': ['बिलहरू', 'बिल'],
  'Paid': ['तिरियो', 'भुगतान हुआ'],
  'Waiting': ['पर्खँदै', 'इंतज़ार में'],
  'Cancelled': ['रद्द', 'रद्द'],
  'Print receipt': ['रसिद छाप्नुहोस्', 'रसीद प्रिंट करें'],
  'Show payment QR': ['भुक्तानी QR देखाउनुहोस्', 'भुगतान QR दिखाएँ'],
  'Free this table': ['यो टेबल खाली गर्नुहोस्', 'यह टेबल खाली करें'],
  'Guests left without paying': ['पाहुना नतिरी गए', 'मेहमान बिना चुकाए चले गए'],
  'Bill not made': ['बिल बनेन', 'बिल नहीं बना'],
  'Bill for {name}': ['{name} को बिल', '{name} का बिल'],
  'Split bill for {name}': ['{name} को बिल बाँड्नुहोस्', '{name} का बिल बाँटें'],
  'To split, lower the quantities to what this guest pays for. The rest stays on the table.': [
    'बिल बाँड्न, यी पाहुनाले तिर्ने जति मात्र सङ्ख्या राख्नुहोस्। बाँकी टेबलमै रहन्छ।',
    'बिल बाँटने के लिए मात्रा उतनी करें जितना यह मेहमान चुकाएगा। बाकी टेबल पर रहेगा।'],
  '{n} of {all}': ['{all} मध्ये {n}', '{all} में से {n}'],
  'This bill': ['यो बिल', 'यह बिल'],
  'Billing…': ['बिल बन्दै…', 'बिल बन रहा है…'],
  'Paid by {method}': ['{method} बाट तिरियो', '{method} से भुगतान हुआ'],
};

const DICTS: Record<Exclude<Lang, 'en'>, Record<string, string>> = {
  ne: Object.fromEntries(Object.entries(T).map(([k, v]) => [k, v[0]])),
  hi: Object.fromEntries(Object.entries(T).map(([k, v]) => [k, v[1]])),
};

/** Has a translation for this key in both Nepali and Hindi. */
export const hasKey = (key: string) => key in T;

/** The text for key in lang (English if there is none), with {gaps} filled from vars. */
export function translate(lang: Lang, key: string, vars?: Vars): string {
  const text = lang === 'en' ? key : DICTS[lang][key] ?? key;
  return vars ? text.replace(/\{(\w+)\}/g, (m, name: string) => (name in vars ? String(vars[name]) : m)) : text;
}

/** For the completeness test: every key with its gaps per language. */
export const ENTRIES = T;
