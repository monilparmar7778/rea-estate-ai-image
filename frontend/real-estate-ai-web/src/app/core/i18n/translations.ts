import { ContentLanguage } from '../models/content.models';

/**
 * UI chrome localization (navigation, buttons, labels, empty/error states).
 * This is a *separate* concern from Phase 5's AI-generated marketing copy
 * (MarketingAsset.textContent) - that content is authored per-language by
 * the backend AI providers; this dictionary only covers static app text.
 *
 * Deliberately a flat, lightweight key->string map rather than a full i18n
 * framework (ngx-translate, Angular's built-in $localize, etc.) - the
 * product only ships 3 fixed languages for V1 and this is trivial to keep
 * in sync and extend. See docs/AI.md's "Frontend language architecture"
 * section for how to add a future language.
 */
const EN = {
  'nav.dashboard': 'Dashboard',
  'nav.properties': 'Properties',
  'nav.signOut': 'Sign out',

  'dashboard.manageProperties': 'Manage Properties',
  'dashboard.manageSubtitle': 'Add a property, upload photos, and click "✨ Market This Property" to generate its marketing kit.',
  'dashboard.goToProperties': 'Go to Properties →',

  'properties.title': 'Properties',
  'properties.addProperty': '+ Add Property',
  'properties.noProperties': 'No properties yet',
  'properties.noPropertiesHint': 'Add your first property to start building its marketing kit.',
  'properties.loading': 'Loading...',
  'properties.loadError': 'Unable to load properties. Please try again.',

  'form.addTitle': 'Add Property',
  'form.editTitle': 'Edit Property',
  'form.basicInfo': 'Basic Information',
  'form.location': 'Location',
  'form.specifications': 'Specifications',
  'form.builderLegal': 'Builder & Legal (optional)',
  'form.cancel': 'Cancel',
  'form.save': 'Save Changes',
  'form.add': 'Add Property',
  'form.saving': 'Saving...',
  'form.loading': 'Loading...',

  'detail.back': '← Back to properties',
  'detail.edit': 'Edit',
  'detail.delete': 'Delete',
  'detail.photos': 'Photos',
  'detail.dragDrop': 'Drag & drop photos here, or tap to choose (JPG, PNG, WEBP)',
  'detail.uploading': 'Uploading...',
  'detail.details': 'Details',
  'detail.description': 'Description',
  'detail.amenities': 'Amenities',
  'detail.loading': 'Loading...',
  'detail.notFound': 'Property not found.',

  'marketing.title': 'Marketing Content',
  'marketing.ctaTitle': '✨ Market This Property',
  'marketing.ctaSubtitle':
    'One click generates the full marketing kit: descriptions, social posts, a carousel, reel script, and a 30-day content calendar - in English, Gujarati, and Hindi.',
  'marketing.generateButton': 'Generate Marketing Kit',
  'marketing.regenerateAll': 'Regenerate all',
  'marketing.copy': 'Copy',
  'marketing.copied': 'Copied!',
  'marketing.regenerate': 'Regenerate',
  'marketing.regenerating': 'Regenerating...',
  'marketing.loading': 'Loading marketing kit...',
  'marketing.pleaseWait': "This can take a moment - please don't close this page.",
  'marketing.failed': 'Failed',
  'marketing.generating': 'Generating...',
  'marketing.stageEnglish': 'Generating property description, captions & WhatsApp message...',
  'marketing.stageGujarati': 'Generating Gujarati content...',
  'marketing.stageHindi': 'Generating Hindi content...',

  'job.queued': 'Your marketing kit is queued.',
  'job.processing': 'Creating your marketing content...',
  'job.completed': 'Marketing kit is ready.',
  'job.failed': 'Marketing generation failed. Please try again.',
  'job.cancelled': 'Marketing kit generation was cancelled.',
  'job.retry': 'Retry',

  'auth.loginTagline': 'Market every property like a professional.',
  'auth.registerTagline': 'Create your real-estate workspace',
  'auth.signIn': 'Sign In',
  'auth.signingIn': 'Signing in...',
  'auth.email': 'Email',
  'auth.password': 'Password',
  'auth.createWorkspace': 'Create Workspace',
  'auth.creatingWorkspace': 'Creating workspace...',
  'auth.newHere': 'New to RealEstateAI?',
  'auth.createYourWorkspace': 'Create your workspace',
  'auth.alreadyHaveAccount': 'Already have an account?',
  'auth.signInLink': 'Sign in',

  'common.save': 'Save',
  'common.cancel': 'Cancel',
  'common.delete': 'Delete',
  'common.loading': 'Loading...',
  'common.error': 'Something went wrong. Please try again.',

  'language.select': 'Language',
};

const GU: Record<TranslationKey, string> = {
  'nav.dashboard': 'ડેશબોર્ડ',
  'nav.properties': 'પ્રોપર્ટીઝ',
  'nav.signOut': 'સાઇન આઉટ',

  'dashboard.manageProperties': 'પ્રોપર્ટીઝ મેનેજ કરો',
  'dashboard.manageSubtitle': 'પ્રોપર્ટી ઉમેરો, ફોટા અપલોડ કરો, અને તેની માર્કેટિંગ કિટ બનાવવા માટે "✨ Market This Property" પર ક્લિક કરો.',
  'dashboard.goToProperties': 'પ્રોપર્ટીઝ પર જાઓ →',

  'properties.title': 'પ્રોપર્ટીઝ',
  'properties.addProperty': '+ પ્રોપર્ટી ઉમેરો',
  'properties.noProperties': 'હજુ સુધી કોઈ પ્રોપર્ટી નથી',
  'properties.noPropertiesHint': 'તેની માર્કેટિંગ કિટ બનાવવાનું શરૂ કરવા માટે તમારી પ્રથમ પ્રોપર્ટી ઉમેરો.',
  'properties.loading': 'લોડ થઈ રહ્યું છે...',
  'properties.loadError': 'પ્રોપર્ટીઝ લોડ કરવામાં અસમર્થ. કૃપા કરીને ફરી પ્રયાસ કરો.',

  'form.addTitle': 'પ્રોપર્ટી ઉમેરો',
  'form.editTitle': 'પ્રોપર્ટી સંપાદિત કરો',
  'form.basicInfo': 'મૂળભૂત માહિતી',
  'form.location': 'સ્થળ',
  'form.specifications': 'વિશિષ્ટતાઓ',
  'form.builderLegal': 'બિલ્ડર અને કાનૂની (વૈકલ્પિક)',
  'form.cancel': 'રદ કરો',
  'form.save': 'ફેરફારો સાચવો',
  'form.add': 'પ્રોપર્ટી ઉમેરો',
  'form.saving': 'સાચવી રહ્યું છે...',
  'form.loading': 'લોડ થઈ રહ્યું છે...',

  'detail.back': '← પ્રોપર્ટીઝ પર પાછા જાઓ',
  'detail.edit': 'સંપાદિત કરો',
  'detail.delete': 'ડિલીટ કરો',
  'detail.photos': 'ફોટા',
  'detail.dragDrop': 'ફોટા અહીં ડ્રેગ અને ડ્રોપ કરો, અથવા પસંદ કરવા માટે ટેપ કરો (JPG, PNG, WEBP)',
  'detail.uploading': 'અપલોડ થઈ રહ્યું છે...',
  'detail.details': 'વિગતો',
  'detail.description': 'વર્ણન',
  'detail.amenities': 'સુવિધાઓ',
  'detail.loading': 'લોડ થઈ રહ્યું છે...',
  'detail.notFound': 'પ્રોપર્ટી મળી નથી.',

  'marketing.title': 'માર્કેટિંગ કન્ટેન્ટ',
  'marketing.ctaTitle': '✨ આ પ્રોપર્ટીનું માર્કેટિંગ કરો',
  'marketing.ctaSubtitle':
    'એક ક્લિકમાં સંપૂર્ણ માર્કેટિંગ કિટ બને છે: વર્ણનો, સોશિયલ પોસ્ટ્સ, કેરોસેલ, રીલ સ્ક્રિપ્ટ, અને 30-દિવસનું કન્ટેન્ટ કેલેન્ડર - અંગ્રેજી, ગુજરાતી અને હિન્દીમાં.',
  'marketing.generateButton': 'માર્કેટિંગ કિટ બનાવો',
  'marketing.regenerateAll': 'બધું ફરીથી બનાવો',
  'marketing.copy': 'કોપી કરો',
  'marketing.copied': 'કોપી થયું!',
  'marketing.regenerate': 'ફરીથી બનાવો',
  'marketing.regenerating': 'ફરીથી બની રહ્યું છે...',
  'marketing.loading': 'માર્કેટિંગ કિટ લોડ થઈ રહી છે...',
  'marketing.pleaseWait': 'આમાં થોડો સમય લાગી શકે છે - કૃપા કરીને આ પેજ બંધ ન કરો.',
  'marketing.failed': 'નિષ્ફળ',
  'marketing.generating': 'બની રહ્યું છે...',
  'marketing.stageEnglish': 'પ્રોપર્ટીનું વર્ણન, કેપ્શન અને WhatsApp મેસેજ બની રહ્યા છે...',
  'marketing.stageGujarati': 'ગુજરાતી કન્ટેન્ટ બની રહ્યું છે...',
  'marketing.stageHindi': 'હિન્દી કન્ટેન્ટ બની રહ્યું છે...',

  'job.queued': 'તમારી માર્કેટિંગ કિટ કતારમાં છે.',
  'job.processing': 'તમારું માર્કેટિંગ કન્ટેન્ટ બની રહ્યું છે...',
  'job.completed': 'માર્કેટિંગ કિટ તૈયાર છે.',
  'job.failed': 'માર્કેટિંગ જનરેશન નિષ્ફળ થયું. કૃપા કરીને ફરી પ્રયાસ કરો.',
  'job.cancelled': 'માર્કેટિંગ કિટ જનરેશન રદ કરવામાં આવ્યું.',
  'job.retry': 'ફરીથી પ્રયાસ કરો',

  'auth.loginTagline': 'દરેક પ્રોપર્ટીનું વ્યાવસાયિક રીતે માર્કેટિંગ કરો.',
  'auth.registerTagline': 'તમારું રિયલ-એસ્ટેટ વર્કસ્પેસ બનાવો',
  'auth.signIn': 'સાઇન ઇન',
  'auth.signingIn': 'સાઇન ઇન થઈ રહ્યું છે...',
  'auth.email': 'ઈમેલ',
  'auth.password': 'પાસવર્ડ',
  'auth.createWorkspace': 'વર્કસ્પેસ બનાવો',
  'auth.creatingWorkspace': 'વર્કસ્પેસ બની રહ્યું છે...',
  'auth.newHere': 'RealEstateAI પર નવા છો?',
  'auth.createYourWorkspace': 'તમારું વર્કસ્પેસ બનાવો',
  'auth.alreadyHaveAccount': 'પહેલેથી જ ખાતું છે?',
  'auth.signInLink': 'સાઇન ઇન કરો',

  'common.save': 'સાચવો',
  'common.cancel': 'રદ કરો',
  'common.delete': 'ડિલીટ કરો',
  'common.loading': 'લોડ થઈ રહ્યું છે...',
  'common.error': 'કંઈક ખોટું થયું. કૃપા કરીને ફરી પ્રયાસ કરો.',

  'language.select': 'ભાષા',
};

const HI: Record<TranslationKey, string> = {
  'nav.dashboard': 'डैशबोर्ड',
  'nav.properties': 'प्रॉपर्टीज़',
  'nav.signOut': 'साइन आउट',

  'dashboard.manageProperties': 'प्रॉपर्टीज़ प्रबंधित करें',
  'dashboard.manageSubtitle': 'प्रॉपर्टी जोड़ें, फ़ोटो अपलोड करें, और इसकी मार्केटिंग किट बनाने के लिए "✨ Market This Property" पर क्लिक करें.',
  'dashboard.goToProperties': 'प्रॉपर्टीज़ पर जाएं →',

  'properties.title': 'प्रॉपर्टीज़',
  'properties.addProperty': '+ प्रॉपर्टी जोड़ें',
  'properties.noProperties': 'अभी तक कोई प्रॉपर्टी नहीं',
  'properties.noPropertiesHint': 'इसकी मार्केटिंग किट बनाना शुरू करने के लिए अपनी पहली प्रॉपर्टी जोड़ें.',
  'properties.loading': 'लोड हो रहा है...',
  'properties.loadError': 'प्रॉपर्टीज़ लोड करने में असमर्थ. कृपया फिर से प्रयास करें.',

  'form.addTitle': 'प्रॉपर्टी जोड़ें',
  'form.editTitle': 'प्रॉपर्टी संपादित करें',
  'form.basicInfo': 'बुनियादी जानकारी',
  'form.location': 'स्थान',
  'form.specifications': 'विशिष्टताएं',
  'form.builderLegal': 'बिल्डर और कानूनी (वैकल्पिक)',
  'form.cancel': 'रद्द करें',
  'form.save': 'परिवर्तन सहेजें',
  'form.add': 'प्रॉपर्टी जोड़ें',
  'form.saving': 'सहेजा जा रहा है...',
  'form.loading': 'लोड हो रहा है...',

  'detail.back': '← प्रॉपर्टीज़ पर वापस जाएं',
  'detail.edit': 'संपादित करें',
  'detail.delete': 'हटाएं',
  'detail.photos': 'फ़ोटो',
  'detail.dragDrop': 'फ़ोटो यहां खींचें और छोड़ें, या चुनने के लिए टैप करें (JPG, PNG, WEBP)',
  'detail.uploading': 'अपलोड हो रहा है...',
  'detail.details': 'विवरण',
  'detail.description': 'विवरण',
  'detail.amenities': 'सुविधाएं',
  'detail.loading': 'लोड हो रहा है...',
  'detail.notFound': 'प्रॉपर्टी नहीं मिली.',

  'marketing.title': 'मार्केटिंग कंटेंट',
  'marketing.ctaTitle': '✨ इस प्रॉपर्टी की मार्केटिंग करें',
  'marketing.ctaSubtitle':
    'एक क्लिक में पूरी मार्केटिंग किट बनती है: विवरण, सोशल पोस्ट, कैरोसेल, रील स्क्रिप्ट, और 30-दिन का कंटेंट कैलेंडर - अंग्रेज़ी, गुजराती और हिंदी में.',
  'marketing.generateButton': 'मार्केटिंग किट बनाएं',
  'marketing.regenerateAll': 'सभी को फिर से बनाएं',
  'marketing.copy': 'कॉपी करें',
  'marketing.copied': 'कॉपी हो गया!',
  'marketing.regenerate': 'फिर से बनाएं',
  'marketing.regenerating': 'फिर से बनाया जा रहा है...',
  'marketing.loading': 'मार्केटिंग किट लोड हो रही है...',
  'marketing.pleaseWait': 'इसमें थोड़ा समय लग सकता है - कृपया यह पेज बंद न करें.',
  'marketing.failed': 'विफल',
  'marketing.generating': 'बनाया जा रहा है...',
  'marketing.stageEnglish': 'प्रॉपर्टी का विवरण, कैप्शन और WhatsApp संदेश बनाया जा रहा है...',
  'marketing.stageGujarati': 'गुजराती कंटेंट बनाया जा रहा है...',
  'marketing.stageHindi': 'हिंदी कंटेंट बनाया जा रहा है...',

  'job.queued': 'आपकी मार्केटिंग किट कतार में है.',
  'job.processing': 'आपका मार्केटिंग कंटेंट बनाया जा रहा है...',
  'job.completed': 'मार्केटिंग किट तैयार है.',
  'job.failed': 'मार्केटिंग जनरेशन विफल हुआ. कृपया फिर से प्रयास करें.',
  'job.cancelled': 'मार्केटिंग किट जनरेशन रद्द कर दिया गया.',
  'job.retry': 'फिर से प्रयास करें',

  'auth.loginTagline': 'हर प्रॉपर्टी की मार्केटिंग एक पेशेवर की तरह करें.',
  'auth.registerTagline': 'अपना रियल-एस्टेट वर्कस्पेस बनाएं',
  'auth.signIn': 'साइन इन',
  'auth.signingIn': 'साइन इन हो रहा है...',
  'auth.email': 'ईमेल',
  'auth.password': 'पासवर्ड',
  'auth.createWorkspace': 'वर्कस्पेस बनाएं',
  'auth.creatingWorkspace': 'वर्कस्पेस बनाया जा रहा है...',
  'auth.newHere': 'RealEstateAI पर नए हैं?',
  'auth.createYourWorkspace': 'अपना वर्कस्पेस बनाएं',
  'auth.alreadyHaveAccount': 'पहले से ही खाता है?',
  'auth.signInLink': 'साइन इन करें',

  'common.save': 'सहेजें',
  'common.cancel': 'रद्द करें',
  'common.delete': 'हटाएं',
  'common.loading': 'लोड हो रहा है...',
  'common.error': 'कुछ गलत हो गया. कृपया फिर से प्रयास करें.',

  'language.select': 'भाषा',
};

export type TranslationKey = keyof typeof EN;

export const TRANSLATIONS: Record<ContentLanguage, Record<TranslationKey, string>> = {
  English: EN,
  Gujarati: GU,
  Hindi: HI,
};
