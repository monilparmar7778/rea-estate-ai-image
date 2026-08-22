using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Ai;

/// <summary>
/// Per-language vocabulary for the mock provider's templated copy. Real
/// natural-language generation for Gujarati/Hindi comes from Gemini in
/// production - these are grammatically-correct but fixed phrase templates,
/// good enough for development/testing without an API key. See docs/AI.md.
/// </summary>
internal static class PropertyPhrases
{
    public static string PropertyType(string type, ContentLanguage language) => (type, language) switch
    {
        ("Apartment", ContentLanguage.Gujarati) => "ફ્લેટ",
        ("Apartment", ContentLanguage.Hindi) => "अपार्टमेंट",
        ("Villa", ContentLanguage.Gujarati) => "વિલા",
        ("Villa", ContentLanguage.Hindi) => "विला",
        ("Plot", ContentLanguage.Gujarati) => "પ્લોટ",
        ("Plot", ContentLanguage.Hindi) => "प्लॉट",
        ("Commercial", ContentLanguage.Gujarati) => "કોમર્શિયલ પ્રોપર્ટી",
        ("Commercial", ContentLanguage.Hindi) => "कमर्शियल प्रॉपर्टी",
        ("Office", ContentLanguage.Gujarati) => "ઓફિસ",
        ("Office", ContentLanguage.Hindi) => "ऑफिस",
        ("Shop", ContentLanguage.Gujarati) => "દુકાન",
        ("Shop", ContentLanguage.Hindi) => "दुकान",
        ("Warehouse", ContentLanguage.Gujarati) => "વેરહાઉસ",
        ("Warehouse", ContentLanguage.Hindi) => "वेयरहाउस",
        ("Land", ContentLanguage.Gujarati) => "જમીન",
        ("Land", ContentLanguage.Hindi) => "ज़मीन",
        ("IndependentHouse", ContentLanguage.Gujarati) => "ઈન્ડિપેન્ડન્ટ હાઉસ",
        ("IndependentHouse", ContentLanguage.Hindi) => "इंडिपेंडेंट हाउस",
        (_, ContentLanguage.Gujarati) => "પ્રોપર્ટી",
        (_, ContentLanguage.Hindi) => "प्रॉपर्टी",
        _ => type,
    };

    public static string TransactionVerb(string transactionType, ContentLanguage language) => (transactionType, language) switch
    {
        ("Sale", ContentLanguage.Gujarati) => "વેચાણ માટે",
        ("Sale", ContentLanguage.Hindi) => "बिक्री के लिए",
        ("Rent", ContentLanguage.Gujarati) => "ભાડે આપવા માટે",
        ("Rent", ContentLanguage.Hindi) => "किराए के लिए",
        ("Lease", ContentLanguage.Gujarati) => "લીઝ પર",
        ("Lease", ContentLanguage.Hindi) => "लीज़ पर",
        (_, ContentLanguage.Gujarati) => "ઉપલબ્ધ",
        (_, ContentLanguage.Hindi) => "उपलब्ध",
        _ => transactionType,
    };

    public static string Furnishing(string furnishing, ContentLanguage language) => (furnishing, language) switch
    {
        ("Unfurnished", ContentLanguage.Gujarati) => "અનફર્નિશ્ડ",
        ("Unfurnished", ContentLanguage.Hindi) => "अनफर्निश्ड",
        ("Unfurnished", _) => "Unfurnished",
        ("SemiFurnished", ContentLanguage.Gujarati) => "સેમી ફર્નિશ્ડ",
        ("SemiFurnished", ContentLanguage.Hindi) => "सेमी फर्निश्ड",
        ("SemiFurnished", _) => "Semi Furnished",
        ("FullyFurnished", ContentLanguage.Gujarati) => "સંપૂર્ણ ફર્નિશ્ડ",
        ("FullyFurnished", ContentLanguage.Hindi) => "पूरी तरह फर्निश्ड",
        ("FullyFurnished", _) => "Fully Furnished",
        _ => furnishing,
    };

    public static string AreaUnit(string unit, ContentLanguage language) => (unit, language) switch
    {
        ("SqFt", ContentLanguage.Gujarati) => "ચો.ફૂટ",
        ("SqFt", ContentLanguage.Hindi) => "वर्ग फुट",
        ("SqYd", ContentLanguage.Gujarati) => "ચો.વાર",
        ("SqYd", ContentLanguage.Hindi) => "वर्ग गज",
        ("SqFt", _) => "Sq.Ft.",
        ("SqYd", _) => "Sq.Yd.",
        _ => unit,
    };

    public static string Bhk(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "BHK",
        ContentLanguage.Hindi => "BHK",
        _ => "BHK",
    };

    public static string PriceLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "કિંમત",
        ContentLanguage.Hindi => "कीमत",
        _ => "Price",
    };

    public static string SiteVisitCta(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "સાઇટ વિઝિટ બુક કરવા માટે આજે જ સંપર્ક કરો.",
        ContentLanguage.Hindi => "साइट विज़िट बुक करने के लिए आज ही संपर्क करें।",
        _ => "Contact us today to schedule a site visit.",
    };

    public static string AmenitiesLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "સુવિધાઓ",
        ContentLanguage.Hindi => "सुविधाएं",
        _ => "Amenities",
    };

    public static string ReraLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "RERA નંબર",
        ContentLanguage.Hindi => "RERA नंबर",
        _ => "RERA No.",
    };

    public static string BuilderLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "બિલ્ડર",
        ContentLanguage.Hindi => "बिल्डर",
        _ => "Builder",
    };

    public static string PossessionLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "પઝેશન",
        ContentLanguage.Hindi => "पज़ेशन",
        _ => "Possession",
    };

    /// <summary>Used by the Brochure PDF (Phase 11) - "Property Details" section heading.</summary>
    public static string DetailsLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "પ્રોપર્ટીની વિગતો",
        ContentLanguage.Hindi => "प्रॉपर्टी विवरण",
        _ => "Property Details",
    };

    public static string DescriptionLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "વર્ણન",
        ContentLanguage.Hindi => "विवरण",
        _ => "Description",
    };

    public static string FloorLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "માળ",
        ContentLanguage.Hindi => "मंज़िल",
        _ => "Floor",
    };

    public static string AreaLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "ક્ષેત્રફળ",
        ContentLanguage.Hindi => "क्षेत्रफल",
        _ => "Area",
    };

    /// <summary>The brochure's real contact line - "Listed by {Organization.Name}", never a fabricated agent.</summary>
    public static string ListedByLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "દ્વારા લિસ્ટેડ",
        ContentLanguage.Hindi => "द्वारा सूचीबद्ध",
        _ => "Listed by",
    };

    /// <summary>Used by the Reel's "key numbers" scene (Phase 7) - a real bedroom count, never invented.</summary>
    public static string BedroomsLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "બેડરૂમ",
        ContentLanguage.Hindi => "बेडरूम",
        _ => "Bedrooms",
    };

    public static string BathroomsLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "બાથરૂમ",
        ContentLanguage.Hindi => "बाथरूम",
        _ => "Bathrooms",
    };

    public static string ParkingLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "પાર્કિંગ",
        ContentLanguage.Hindi => "पार्किंग",
        _ => "Parking",
    };

    /// <summary>Used by the Brochure PDF's photo gallery page (Phase 8) - real additional property photos only.</summary>
    public static string GalleryLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "ફોટો ગેલેરી",
        ContentLanguage.Hindi => "फ़ोटो गैलरी",
        _ => "Photo Gallery",
    };

    /// <summary>Brochure page 2's card-grid section heading.</summary>
    public static string PropertyOverviewLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "પ્રોપર્ટી ઓવરવ્યુ",
        ContentLanguage.Hindi => "प्रॉपर्टी ओवरव्यू",
        _ => "Property Overview",
    };

    /// <summary>Brochure page 2's description section heading (the agent's own free-text Description field).</summary>
    public static string AboutLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "પ્રોપર્ટી વિશે",
        ContentLanguage.Hindi => "प्रॉपर्टी के बारे में",
        _ => "About the Property",
    };

    /// <summary>One of the Brochure's overview-card labels (For Sale/For Rent/On Lease itself is TransactionVerb - this is just the card's own label).</summary>
    public static string TransactionLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "વ્યવહાર",
        ContentLanguage.Hindi => "लेन-देन",
        _ => "Transaction",
    };

    public static string LocationLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "સ્થળ",
        ContentLanguage.Hindi => "स्थान",
        _ => "Location",
    };

    /// <summary>The Brochure's final CTA page headline.</summary>
    public static string InterestedLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "આ પ્રોપર્ટીમાં રસ છે?",
        ContentLanguage.Hindi => "इस प्रॉपर्टी में रुचि है?",
        _ => "Interested in this property?",
    };

    public static string ContactLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "સંપર્ક",
        ContentLanguage.Hindi => "संपर्क",
        _ => "Contact",
    };

    /// <summary>Brochure overview card label for the property-type value (distinct from Furnishing's own card, so the two cards never share the same "Property Details" label).</summary>
    public static string TypeLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "પ્રકાર",
        ContentLanguage.Hindi => "प्रकार",
        _ => "Type",
    };

    public static string FurnishingLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "ફર્નિશિંગ",
        ContentLanguage.Hindi => "फर्निशिंग",
        _ => "Furnishing",
    };

    /// <summary>Brochure page footer - "Page X of Y".</summary>
    public static string PageLabel(ContentLanguage language) => language switch
    {
        ContentLanguage.Gujarati => "પાનું",
        ContentLanguage.Hindi => "पृष्ठ",
        _ => "Page",
    };
}
