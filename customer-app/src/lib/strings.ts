import { SHOP_STRINGS } from '../../../web/apps/shop/src/lib/shop-strings.ts';

/**
 * The app's words in Nepali and Hindi, keyed by the English text. Most come from the customer website, so both say the same;
 * the ones only the app uses are below, as [Nepali, Hindi]. A first draft: have a native speaker read them before launch.
 * strings.test.ts fails when a text in the app has no entry in either.
 */
export type Lang = 'en' | 'ne' | 'hi';
export type Vars = Record<string, string | number>;
export const LANGS: { code: Lang; label: string }[] = [{ code: 'en', label: 'English' }, { code: 'ne', label: 'नेपाली' }, { code: 'hi', label: 'हिन्दी' }];

export const APP_STRINGS: Record<string, [string, string]> = {
  "Order": ["अर्डर", "ऑर्डर"],
  "Back": ["पछाडि", "वापस"],
  "Language": ["भाषा", "भाषा"],
  "Privacy": ["गोपनीयता", "निजता"],
  "Can't reach the restaurant. Check your internet and try again.": ["रेस्टुरेन्टसँग जोडिन सकिएन। इन्टरनेट हेर्नुहोस् र फेरि प्रयास गर्नुहोस्।", "रेस्टोरेंट से जुड़ नहीं पाए। इंटरनेट देखें और फिर कोशिश करें।"],
  "Too many tries. Please wait a minute.": ["धेरै पटक प्रयास भयो। एक मिनेट पर्खनुहोस्।", "बहुत बार कोशिश हुई। एक मिनट रुकें।"],
  "Please sign in again.": ["फेरि साइन इन गर्नुहोस्।", "फिर से साइन इन करें।"],
  "Not found.": ["भेटिएन।", "नहीं मिला।"],
  "Something went wrong. Please try again.": ["केही गडबड भयो। फेरि प्रयास गर्नुहोस्।", "कुछ गड़बड़ हुई। फिर कोशिश करें।"],
  "This isn't switched on yet. Please ask the restaurant to delete your account.": ["यो सुविधा अझै सुरु भएको छैन। खाता मेटाउन रेस्टुरेन्टलाई भन्नुहोस्।", "यह सुविधा अभी चालू नहीं है। खाता हटाने के लिए रेस्टोरेंट से कहें।"],
  "Use your account's number to pay from your wallet.": ["वालेटबाट तिर्न आफ्नै खाताको नम्बर राख्नुहोस्।", "वॉलेट से भुगतान के लिए अपने खाते का नंबर डालें।"],
  "Your wallet needs more money for this order.": ["यो अर्डरका लागि वालेटमा पैसा पुग्दैन।", "इस ऑर्डर के लिए वॉलेट में पैसे कम हैं।"],
  "We couldn't hear back from the restaurant. Press the button again: it won't be ordered twice.": ["रेस्टुरेन्टबाट जवाफ आएन। फेरि बटन थिच्नुहोस्: दुई पटक अर्डर हुँदैन।", "रेस्टोरेंट से जवाब नहीं आया। बटन फिर दबाएँ: ऑर्डर दो बार नहीं होगा।"],
  "Your basket is empty.": ["तपाईंको टोकरी खाली छ।", "आपकी टोकरी खाली है।"],
  "Choose where we should deliver.": ["कहाँ पुर्‍याउने हो छान्नुहोस्।", "चुनें कि कहाँ पहुँचाना है।"],
  "Mark where we should deliver on the map, or share your location.": ["कहाँ पुर्‍याउने हो नक्सामा छान्नुहोस्, वा आफ्नो लोकेसन दिनुहोस्।", "नक्शे पर चुनें कि कहाँ पहुँचाना है, या अपनी लोकेशन दें।"],
  "Location wasn't shared. Tap the map instead.": ["लोकेसन दिइएन। बरु नक्सामा थिच्नुहोस्।", "लोकेशन नहीं दी गई। इसके बजाय नक्शे पर टैप करें।"],
  "Enter your delivery address.": ["डेलिभरी ठेगाना लेख्नुहोस्।", "डिलीवरी का पता लिखें।"],
  "Enter your name.": ["आफ्नो नाम लेख्नुहोस्।", "अपना नाम लिखें।"],
  "Enter your mobile number.": ["आफ्नो मोबाइल नम्बर लेख्नुहोस्।", "अपना मोबाइल नंबर लिखें।"],
  "No account needed. Sign in on the Account tab to keep your addresses and see all your orders.": ["खाता चाहिँदैन। ठेगाना राख्न र सबै अर्डर हेर्न खाता ट्याबमा साइन इन गर्नुहोस्।", "खाता ज़रूरी नहीं। पते सहेजने और सभी ऑर्डर देखने के लिए खाता टैब में साइन इन करें।"],
  "Save this address as": ["यो ठेगाना यस नाममा राख्नुहोस्", "यह पता इस नाम से सहेजें"],
  "Share my location with the rider": ["राइडरलाई मेरो लोकेसन दिनुहोस्", "राइडर को मेरी लोकेशन दें"],
  "Location shared with the rider": ["राइडरलाई लोकेसन दिइयो", "राइडर को लोकेशन दे दी गई"],
  "We send this spot to the restaurant and rider so they can find you.": ["तपाईंलाई भेट्टाउन यो ठाउँ रेस्टुरेन्ट र राइडरलाई पठाउँछौं।", "आप तक पहुँचने के लिए यह जगह रेस्टोरेंट और राइडर को भेजी जाती है।"],
  "Order alerts": ["अर्डरका सूचना", "ऑर्डर की सूचनाएँ"],
  "On. We tell you when your order moves on.": ["खुला छ। अर्डर अघि बढेपछि खबर गर्छौं।", "चालू हैं। ऑर्डर आगे बढ़ने पर हम बताएँगे।"],
  "Off. Turn them on to hear when your order moves on.": ["बन्द छ। अर्डर अघि बढेको थाहा पाउन खोल्नुहोस्।", "बंद हैं। ऑर्डर आगे बढ़ने की खबर पाने के लिए चालू करें।"],
  "Turn on order alerts": ["अर्डरका सूचना खोल्नुहोस्", "ऑर्डर की सूचनाएँ चालू करें"],
  "Delivery map": ["डेलिभरी नक्सा", "डिलीवरी नक्शा"],
  "Zoom in": ["ठूलो पार्नुहोस्", "बड़ा करें"],
  "Zoom out": ["सानो पार्नुहोस्", "छोटा करें"],
  "Centre": ["बीचमा ल्याउनुहोस्", "बीच में लाएँ"],
  "Call rider": ["राइडरलाई फोन", "राइडर को कॉल"],
  "Call restaurant": ["रेस्टुरेन्टलाई फोन", "रेस्टोरेंट को कॉल"],
  "Keep it": ["राख्नुहोस्", "रहने दें"],
  "After paying, close the payment page to come back here. This screen updates by itself.": ["तिरेपछि यहाँ फर्कन भुक्तानी पेज बन्द गर्नुहोस्। यो पेज आफैं अपडेट हुन्छ।", "भुगतान के बाद यहाँ लौटने के लिए भुगतान पेज बंद करें। यह स्क्रीन अपने आप अपडेट होती है।"],
  "These are the orders placed on this phone. Sign in to keep them all in one place.": ["यी यस फोनबाट गरिएका अर्डर हुन्। सबै एकै ठाउँमा राख्न साइन इन गर्नुहोस्।", "ये इस फ़ोन से किए गए ऑर्डर हैं। सबको एक जगह रखने के लिए साइन इन करें।"],
  "Add an address": ["ठेगाना थप्नुहोस्", "पता जोड़ें"],
  "8 or more characters": ["८ वा बढी अक्षर", "8 या ज़्यादा अक्षर"],
  "Top up at any of our restaurants. Pay with it when you order.": ["हाम्रो कुनै पनि रेस्टुरेन्टमा पैसा थप्नुहोस्। अर्डर गर्दा यसैबाट तिर्नुहोस्।", "हमारे किसी भी रेस्टोरेंट में पैसे डालें। ऑर्डर करते समय इसी से भुगतान करें।"],
  "Order #{n} confirmed": ["अर्डर #{n} पक्का भयो", "ऑर्डर #{n} पक्का हुआ"],
  "{outlet} is making your food.": ["{outlet} मा तपाईंको खाना बन्दैछ।", "{outlet} में आपका खाना बन रहा है।"],
  "Order #{n} is ready": ["अर्डर #{n} तयार छ", "ऑर्डर #{n} तैयार है"],
  "Collect it at Nepali Grains {outlet}.": ["नेपाली ग्रेन्स {outlet} बाट लिनुहोस्।", "नेपाली ग्रेन्स {outlet} से ले लें।"],
  "Order #{n} is on the way": ["अर्डर #{n} बाटोमा छ", "ऑर्डर #{n} रास्ते में है"],
  "{name} is bringing it now.": ["{name} ले ल्याउँदै हुनुहुन्छ।", "{name} ला रहे हैं।"],
  "Your rider is bringing it now.": ["राइडरले ल्याउँदै हुनुहुन्छ।", "राइडर ला रहे हैं।"],
  "Order #{n} delivered": ["अर्डर #{n} पुग्यो", "ऑर्डर #{n} पहुँच गया"],
  "Enjoy your meal! Tap to rate it.": ["खानाको आनन्द लिनुहोस्! स्टार दिन ट्याप गर्नुहोस्।", "खाने का आनंद लें! स्टार देने के लिए टैप करें।"],
  "We couldn't deliver order #{n}": ["अर्डर #{n} पुर्‍याउन सकिएन", "ऑर्डर #{n} पहुँचा नहीं सके"],
  "The restaurant will call you.": ["रेस्टुरेन्टले तपाईंलाई फोन गर्नेछ।", "रेस्टोरेंट आपको कॉल करेगा।"],
  "Order #{n} was cancelled": ["अर्डर #{n} रद्द भयो", "ऑर्डर #{n} रद्द हो गया"],
  "Tap to see it, or call the restaurant.": ["हेर्न ट्याप गर्नुहोस्, वा रेस्टुरेन्टलाई फोन गर्नुहोस्।", "देखने के लिए टैप करें, या रेस्टोरेंट को कॉल करें।"],
};

export const hasKey = (key: string) => key in APP_STRINGS || key in SHOP_STRINGS;

export function translate(lang: Lang, key: string, vars?: Vars): string {
  const row = APP_STRINGS[key] ?? SHOP_STRINGS[key];
  let text = lang === 'ne' && row ? row[0] : lang === 'hi' && row ? row[1] : key;
  if (vars) for (const [k, v] of Object.entries(vars)) text = text.split(`{${k}}`).join(String(v));
  return text;
}
