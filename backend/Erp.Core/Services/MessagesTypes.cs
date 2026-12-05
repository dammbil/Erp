using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Modèle de message fourni (installé au premier usage du module, puis modifiable).</summary>
public record ModeleMessageType(string Code, string Libelle, ObjetMessage Objet, CanalMessage Canal, string Langue, string? Sujet, string Corps);

/// <summary>Modèles de départ en français, anglais et arabe, pour chaque objet courant, en email et en SMS.</summary>
public static class MessagesTypes
{
    static ModeleMessageType E(ObjetMessage o, string l, string libelle, string sujet, string corps) =>
        new($"{o}_EMAIL_{l}".ToUpperInvariant(), libelle, o, CanalMessage.Email, l, sujet, corps);
    static ModeleMessageType S(ObjetMessage o, string l, string libelle, string corps) =>
        new($"{o}_SMS_{l}".ToUpperInvariant(), libelle, o, CanalMessage.Sms, l, null, corps);

    public static IReadOnlyList<ModeleMessageType> Tous() =>
    [
        // ------------------------------------------------------------ Français
        E(ObjetMessage.Libre, "fr", "Message libre", "{{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\n\n\nCordialement,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.Devis, "fr", "Envoi d'un devis", "Devis {{document.numero}} — {{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\nVeuillez trouver ci-dessous notre devis n° {{document.numero}} du {{document.date}}, d'un montant de {{document.montant_ttc}} {{devise}} TTC.\n\nNous restons à votre disposition pour toute précision et serons heureux de traiter votre commande.\n\nCordialement,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.CommandeClient, "fr", "Confirmation de commande", "Confirmation de votre commande {{document.numero}}",
            "Bonjour {{tiers.contact}},\n\nNous vous confirmons la bonne réception de votre commande, enregistrée sous le n° {{document.numero}} du {{document.date}} pour un montant de {{document.montant_ttc}} {{devise}} TTC.\n\nNous vous tiendrons informé de sa livraison.\n\nCordialement,\n{{societe.nom}}"),
        E(ObjetMessage.Facture, "fr", "Envoi d'une facture", "Facture {{document.numero}} — {{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\nVeuillez trouver ci-dessous notre facture n° {{document.numero}} du {{document.date}}, d'un montant de {{document.montant_ttc}} {{devise}} TTC, payable au plus tard le {{document.echeance}}.\n\nCoordonnées bancaires : {{societe.rib}}\n\nNous vous remercions de votre confiance.\n\nCordialement,\n{{societe.nom}}"),
        E(ObjetMessage.Avoir, "fr", "Envoi d'un avoir", "Avoir {{document.numero}} — {{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\nVeuillez trouver ci-dessous notre avoir n° {{document.numero}} du {{document.date}}, d'un montant de {{document.montant_ttc}} {{devise}} TTC.\n\nCordialement,\n{{societe.nom}}"),
        E(ObjetMessage.RappelPaiement, "fr", "Rappel de paiement", "Rappel : factures échues — {{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\nSauf erreur de notre part, les factures suivantes restent impayées à ce jour :\n\n{{relance.liste}}\n\nTotal échu : {{relance.total}} {{devise}}.\n\nNous vous remercions de bien vouloir procéder à leur règlement dans les meilleurs délais. Si votre paiement a été effectué entre-temps, veuillez ne pas tenir compte de ce message.\n\nCoordonnées bancaires : {{societe.rib}}\n\nCordialement,\n{{societe.nom}}\n{{societe.telephone}}"),
        E(ObjetMessage.ConfirmationReglement, "fr", "Accusé de réception d'un règlement", "Règlement reçu — merci",
            "Bonjour {{tiers.contact}},\n\nNous accusons réception de votre règlement de {{reglement.montant}} {{devise}} du {{reglement.date}} et vous en remercions.\n\nCordialement,\n{{societe.nom}}"),
        E(ObjetMessage.BonLivraison, "fr", "Avis de livraison", "Livraison {{document.numero}}",
            "Bonjour {{tiers.contact}},\n\nNous vous informons que votre livraison n° {{document.numero}} est prête / expédiée le {{document.date}}.\n\nCordialement,\n{{societe.nom}}\n{{societe.telephone}}"),
        E(ObjetMessage.BonCommandeFournisseur, "fr", "Bon de commande fournisseur", "Bon de commande {{document.numero}} — {{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\nVeuillez trouver ci-dessous notre bon de commande n° {{document.numero}} du {{document.date}} ({{document.montant_ttc}} {{devise}} TTC), avec une livraison souhaitée le {{document.echeance}}.\n\nMerci de nous confirmer sa prise en compte et le délai de livraison.\n\nCordialement,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.DemandePrix, "fr", "Demande de prix", "Demande de prix {{document.numero}} — {{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\nNous vous remercions de nous adresser votre meilleure offre de prix et votre délai de livraison pour les articles ci-dessous (demande n° {{document.numero}}).\n\nCordialement,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.Prospection, "fr", "Présentation commerciale", "{{societe.nom}} — présentation de nos services",
            "Bonjour {{tiers.contact}},\n\nNous serions heureux de vous présenter {{societe.nom}} et nos solutions. Seriez-vous disponible pour un échange de quelques minutes cette semaine ?\n\nCordialement,\n{{utilisateur.nom}}\n{{societe.nom}}\n{{societe.telephone}} — {{societe.site}}"),
        E(ObjetMessage.Contrat, "fr", "Contrat", "Contrat {{document.numero}} — {{societe.nom}}",
            "Bonjour {{tiers.contact}},\n\nVeuillez trouver ci-joint le contrat n° {{document.numero}} pour relecture et signature.\n\nCordialement,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        S(ObjetMessage.Libre, "fr", "SMS libre", "{{societe.nom}} : "),
        S(ObjetMessage.Devis, "fr", "SMS devis", "{{societe.nom}} : votre devis {{document.numero}} de {{document.montant_ttc}} {{devise}} TTC vous a été envoyé. Contact : {{societe.telephone}}"),
        S(ObjetMessage.CommandeClient, "fr", "SMS commande", "{{societe.nom}} : votre commande {{document.numero}} est bien enregistrée. Merci de votre confiance."),
        S(ObjetMessage.Facture, "fr", "SMS facture", "{{societe.nom}} : facture {{document.numero}} de {{document.montant_ttc}} {{devise}}, échéance le {{document.echeance}}. Merci."),
        S(ObjetMessage.RappelPaiement, "fr", "SMS rappel de paiement", "{{societe.nom}} : rappel, {{relance.nombre}} facture(s) échue(s) pour {{relance.total}} {{devise}}. Merci de régulariser. Si c'est fait, ignorez ce message. {{societe.telephone}}"),
        S(ObjetMessage.ConfirmationReglement, "fr", "SMS règlement reçu", "{{societe.nom}} : nous avons bien reçu votre règlement de {{reglement.montant}} {{devise}}. Merci !"),
        S(ObjetMessage.BonLivraison, "fr", "SMS livraison", "{{societe.nom}} : votre livraison {{document.numero}} est prévue le {{document.date}}. Contact : {{societe.telephone}}"),
        S(ObjetMessage.BonCommandeFournisseur, "fr", "SMS commande fournisseur", "{{societe.nom}} : notre bon de commande {{document.numero}} vous a été envoyé par email. Merci de confirmer la livraison."),

        // ------------------------------------------------------------ English
        E(ObjetMessage.Libre, "en", "Free message", "{{societe.nom}}",
            "Dear {{tiers.contact}},\n\n\n\nBest regards,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.Devis, "en", "Quotation", "Quotation {{document.numero}} — {{societe.nom}}",
            "Dear {{tiers.contact}},\n\nPlease find below our quotation no. {{document.numero}} dated {{document.date}}, for a total of {{document.montant_ttc}} {{devise}} incl. tax.\n\nWe remain at your disposal for any question and look forward to your order.\n\nBest regards,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.CommandeClient, "en", "Order confirmation", "Confirmation of your order {{document.numero}}",
            "Dear {{tiers.contact}},\n\nWe confirm receipt of your order, registered under no. {{document.numero}} dated {{document.date}} for {{document.montant_ttc}} {{devise}} incl. tax.\n\nWe will keep you informed about the delivery.\n\nBest regards,\n{{societe.nom}}"),
        E(ObjetMessage.Facture, "en", "Invoice", "Invoice {{document.numero}} — {{societe.nom}}",
            "Dear {{tiers.contact}},\n\nPlease find below our invoice no. {{document.numero}} dated {{document.date}}, for {{document.montant_ttc}} {{devise}} incl. tax, due on {{document.echeance}}.\n\nBank details: {{societe.rib}}\n\nThank you for your business.\n\nBest regards,\n{{societe.nom}}"),
        E(ObjetMessage.Avoir, "en", "Credit note", "Credit note {{document.numero}} — {{societe.nom}}",
            "Dear {{tiers.contact}},\n\nPlease find below our credit note no. {{document.numero}} dated {{document.date}}, for {{document.montant_ttc}} {{devise}} incl. tax.\n\nBest regards,\n{{societe.nom}}"),
        E(ObjetMessage.RappelPaiement, "en", "Payment reminder", "Reminder: overdue invoices — {{societe.nom}}",
            "Dear {{tiers.contact}},\n\nAccording to our records, the following invoices are still unpaid:\n\n{{relance.liste}}\n\nTotal overdue: {{relance.total}} {{devise}}.\n\nWe would be grateful if you could settle them at your earliest convenience. If payment has already been made, please disregard this message.\n\nBank details: {{societe.rib}}\n\nBest regards,\n{{societe.nom}}\n{{societe.telephone}}"),
        E(ObjetMessage.ConfirmationReglement, "en", "Payment received", "Payment received — thank you",
            "Dear {{tiers.contact}},\n\nWe acknowledge receipt of your payment of {{reglement.montant}} {{devise}} dated {{reglement.date}}. Thank you.\n\nBest regards,\n{{societe.nom}}"),
        E(ObjetMessage.BonLivraison, "en", "Delivery notice", "Delivery {{document.numero}}",
            "Dear {{tiers.contact}},\n\nYour delivery no. {{document.numero}} is ready / shipped on {{document.date}}.\n\nBest regards,\n{{societe.nom}}\n{{societe.telephone}}"),
        E(ObjetMessage.BonCommandeFournisseur, "en", "Purchase order", "Purchase order {{document.numero}} — {{societe.nom}}",
            "Dear {{tiers.contact}},\n\nPlease find below our purchase order no. {{document.numero}} dated {{document.date}} ({{document.montant_ttc}} {{devise}} incl. tax), with requested delivery on {{document.echeance}}.\n\nPlease confirm the order and the delivery date.\n\nBest regards,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.DemandePrix, "en", "Request for quotation", "Request for quotation {{document.numero}} — {{societe.nom}}",
            "Dear {{tiers.contact}},\n\nPlease send us your best price and delivery time for the items below (request no. {{document.numero}}).\n\nBest regards,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.Prospection, "en", "Introduction", "{{societe.nom}} — introducing our services",
            "Dear {{tiers.contact}},\n\nWe would be pleased to introduce {{societe.nom}} and our solutions. Would you be available for a short call this week?\n\nBest regards,\n{{utilisateur.nom}}\n{{societe.nom}}\n{{societe.telephone}} — {{societe.site}}"),
        E(ObjetMessage.Contrat, "en", "Contract", "Contract {{document.numero}} — {{societe.nom}}",
            "Dear {{tiers.contact}},\n\nPlease find attached contract no. {{document.numero}} for review and signature.\n\nBest regards,\n{{utilisateur.nom}}\n{{societe.nom}}"),
        S(ObjetMessage.Libre, "en", "Free SMS", "{{societe.nom}}: "),
        S(ObjetMessage.Devis, "en", "Quotation SMS", "{{societe.nom}}: your quotation {{document.numero}} for {{document.montant_ttc}} {{devise}} has been sent. Contact: {{societe.telephone}}"),
        S(ObjetMessage.CommandeClient, "en", "Order SMS", "{{societe.nom}}: your order {{document.numero}} is confirmed. Thank you."),
        S(ObjetMessage.Facture, "en", "Invoice SMS", "{{societe.nom}}: invoice {{document.numero}} for {{document.montant_ttc}} {{devise}}, due {{document.echeance}}. Thank you."),
        S(ObjetMessage.RappelPaiement, "en", "Payment reminder SMS", "{{societe.nom}}: reminder, {{relance.nombre}} overdue invoice(s) totalling {{relance.total}} {{devise}}. Please settle. Ignore if already paid. {{societe.telephone}}"),
        S(ObjetMessage.ConfirmationReglement, "en", "Payment received SMS", "{{societe.nom}}: we received your payment of {{reglement.montant}} {{devise}}. Thank you!"),
        S(ObjetMessage.BonLivraison, "en", "Delivery SMS", "{{societe.nom}}: your delivery {{document.numero}} is scheduled on {{document.date}}. Contact: {{societe.telephone}}"),
        S(ObjetMessage.BonCommandeFournisseur, "en", "Purchase order SMS", "{{societe.nom}}: our purchase order {{document.numero}} was sent by email. Please confirm delivery."),

        // ------------------------------------------------------------ العربية
        E(ObjetMessage.Libre, "ar", "رسالة حرة", "{{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\n\n\nمع خالص التحية،\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.Devis, "ar", "إرسال عرض سعر", "عرض سعر رقم {{document.numero}} — {{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\nتجدون أدناه عرض السعر رقم {{document.numero}} بتاريخ {{document.date}} بمبلغ {{document.montant_ttc}} {{devise}} شامل الضريبة.\n\nنبقى على استعداد للإجابة عن أي استفسار، ويسعدنا تلقي طلبكم.\n\nمع خالص التحية،\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.CommandeClient, "ar", "تأكيد طلبية", "تأكيد طلبيتكم رقم {{document.numero}}",
            "السيد(ة) {{tiers.contact}}،\n\nنؤكد لكم استلام طلبيتكم المسجلة تحت رقم {{document.numero}} بتاريخ {{document.date}} بمبلغ {{document.montant_ttc}} {{devise}} شامل الضريبة.\n\nسنعلمكم بموعد التسليم.\n\nمع خالص التحية،\n{{societe.nom}}"),
        E(ObjetMessage.Facture, "ar", "إرسال فاتورة", "فاتورة رقم {{document.numero}} — {{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\nتجدون أدناه الفاتورة رقم {{document.numero}} بتاريخ {{document.date}} بمبلغ {{document.montant_ttc}} {{devise}} شامل الضريبة، تستحق الدفع في أجل أقصاه {{document.echeance}}.\n\nالمعطيات البنكية: {{societe.rib}}\n\nشكرًا لثقتكم.\n\nمع خالص التحية،\n{{societe.nom}}"),
        E(ObjetMessage.Avoir, "ar", "إرسال إشعار دائن", "إشعار دائن رقم {{document.numero}} — {{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\nتجدون أدناه الإشعار الدائن رقم {{document.numero}} بتاريخ {{document.date}} بمبلغ {{document.montant_ttc}} {{devise}}.\n\nمع خالص التحية،\n{{societe.nom}}"),
        E(ObjetMessage.RappelPaiement, "ar", "تذكير بالدفع", "تذكير: فواتير مستحقة — {{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\nحسب سجلاتنا، ما تزال الفواتير التالية غير مسددة إلى اليوم:\n\n{{relance.liste}}\n\nالمجموع المستحق: {{relance.total}} {{devise}}.\n\nنرجو منكم التكرم بتسديدها في أقرب الآجال. وإذا تم الدفع في الأثناء، يرجى اعتبار هذه الرسالة لاغية.\n\nالمعطيات البنكية: {{societe.rib}}\n\nمع خالص التحية،\n{{societe.nom}}\n{{societe.telephone}}"),
        E(ObjetMessage.ConfirmationReglement, "ar", "إشعار باستلام دفعة", "تم استلام دفعتكم — شكرًا",
            "السيد(ة) {{tiers.contact}}،\n\nنؤكد استلام دفعتكم بمبلغ {{reglement.montant}} {{devise}} بتاريخ {{reglement.date}}، ونشكركم على ذلك.\n\nمع خالص التحية،\n{{societe.nom}}"),
        E(ObjetMessage.BonLivraison, "ar", "إشعار تسليم", "تسليم رقم {{document.numero}}",
            "السيد(ة) {{tiers.contact}}،\n\nنعلمكم بأن التسليم رقم {{document.numero}} جاهز / تم إرساله بتاريخ {{document.date}}.\n\nمع خالص التحية،\n{{societe.nom}}\n{{societe.telephone}}"),
        E(ObjetMessage.BonCommandeFournisseur, "ar", "أمر شراء", "أمر شراء رقم {{document.numero}} — {{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\nتجدون أدناه أمر الشراء رقم {{document.numero}} بتاريخ {{document.date}} ({{document.montant_ttc}} {{devise}} شامل الضريبة)، والتسليم المطلوب بتاريخ {{document.echeance}}.\n\nنرجو تأكيد الطلب وموعد التسليم.\n\nمع خالص التحية،\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.DemandePrix, "ar", "طلب عرض سعر", "طلب عرض سعر رقم {{document.numero}} — {{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\nنرجو موافاتنا بأفضل أسعاركم وآجال التسليم للأصناف المبينة أدناه (الطلب رقم {{document.numero}}).\n\nمع خالص التحية،\n{{utilisateur.nom}}\n{{societe.nom}}"),
        E(ObjetMessage.Prospection, "ar", "تقديم تجاري", "{{societe.nom}} — تقديم خدماتنا",
            "السيد(ة) {{tiers.contact}}،\n\nيسعدنا أن نقدم لكم {{societe.nom}} وحلولنا. هل يمكننا تحديد موعد لمكالمة قصيرة هذا الأسبوع؟\n\nمع خالص التحية،\n{{utilisateur.nom}}\n{{societe.nom}}\n{{societe.telephone}} — {{societe.site}}"),
        E(ObjetMessage.Contrat, "ar", "عقد", "عقد رقم {{document.numero}} — {{societe.nom}}",
            "السيد(ة) {{tiers.contact}}،\n\nتجدون مرفقًا العقد رقم {{document.numero}} للاطلاع والتوقيع.\n\nمع خالص التحية،\n{{utilisateur.nom}}\n{{societe.nom}}"),
        S(ObjetMessage.Libre, "ar", "رسالة نصية حرة", "{{societe.nom}}: "),
        S(ObjetMessage.Devis, "ar", "رسالة عرض سعر", "{{societe.nom}}: تم إرسال عرض السعر رقم {{document.numero}} بمبلغ {{document.montant_ttc}} {{devise}}. للاتصال: {{societe.telephone}}"),
        S(ObjetMessage.CommandeClient, "ar", "رسالة طلبية", "{{societe.nom}}: تم تسجيل طلبيتكم رقم {{document.numero}}. شكرًا لثقتكم."),
        S(ObjetMessage.Facture, "ar", "رسالة فاتورة", "{{societe.nom}}: الفاتورة رقم {{document.numero}} بمبلغ {{document.montant_ttc}} {{devise}}، تاريخ الاستحقاق {{document.echeance}}. شكرًا."),
        S(ObjetMessage.RappelPaiement, "ar", "رسالة تذكير بالدفع", "{{societe.nom}}: تذكير، {{relance.nombre}} فاتورة مستحقة بمجموع {{relance.total}} {{devise}}. نرجو التسديد، وإن تم الدفع فتجاهلوا هذه الرسالة. {{societe.telephone}}"),
        S(ObjetMessage.ConfirmationReglement, "ar", "رسالة استلام دفعة", "{{societe.nom}}: تم استلام دفعتكم بمبلغ {{reglement.montant}} {{devise}}. شكرًا!"),
        S(ObjetMessage.BonLivraison, "ar", "رسالة تسليم", "{{societe.nom}}: التسليم رقم {{document.numero}} مبرمج بتاريخ {{document.date}}. للاتصال: {{societe.telephone}}"),
        S(ObjetMessage.BonCommandeFournisseur, "ar", "رسالة أمر شراء", "{{societe.nom}}: أرسلنا أمر الشراء رقم {{document.numero}} عبر البريد الإلكتروني. نرجو تأكيد التسليم."),
    ];
}
