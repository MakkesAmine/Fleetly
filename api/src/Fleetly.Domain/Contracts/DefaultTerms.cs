namespace Fleetly.Domain.Contracts;

/// <summary>Fleetly's own clauses, a starting point that each agency edits. Not legal advice.</summary>
public static class DefaultTerms
{
    public const string French = """
        1. Conducteurs. Seules les personnes nommées dans ce contrat peuvent conduire la voiture. Chacune présente l'original de son permis et de sa pièce d'identité.
        2. Usage. La voiture reste en Tunisie. Elle ne peut être ni sous-louée, ni prêtée, ni utilisée pour une course, un transport payant, l'apprentissage de la conduite ou le remorquage.
        3. Conduite. Le client respecte le code de la route, ne conduit pas après avoir bu de l'alcool ou pris un produit qui diminue l'attention, et ferme la voiture à clé quand il la quitte.
        4. État de la voiture. Les dégâts visibles au départ sont notés avec le client. Il rend la voiture dans le même état, avec ses papiers, ses clés et ses équipements.
        5. Carburant. La voiture est rendue avec le même niveau de carburant qu'au départ. Le carburant manquant est facturé au tarif affiché par l'agence.
        6. Prix et paiement. Le prix comprend les jours réservés, le kilométrage illimité, l'assurance obligatoire et les taxes. Le client paie la moitié ou la totalité pour confirmer sa réservation, par virement bancaire ou à l'agence. Le reste est payé à l'agence, avant la remise des clés.
        7. Prolongation. Elle se demande avant l'heure du retour et dépend de la disponibilité de la voiture. Elle prend effet quand l'avenant est signé.
        8. Retard. Après la tolérance indiquée par l'agence, chaque période de 24 heures commencée est due. Une voiture gardée sans accord peut être signalée aux autorités.
        9. Caution. Elle est prise au départ et rendue au retour. L'agence peut en garder une partie pour un dégât nouveau ou un objet manquant, avec un motif écrit et jusqu'au montant de la caution.
        10. Ce que l'assurance ne couvre pas. Les pneus, les vitres, le dessous de la voiture, l'intérieur, la perte des clés ou des papiers, et tout dégât causé par un conducteur non autorisé ou par un usage interdit restent à la charge du client.
        11. Panne. Le client s'arrête dès qu'un voyant rouge s'allume et prévient l'agence. Il ne fait rien réparer sans son accord écrit. L'agence remplace la voiture si elle le peut, sinon elle rembourse les jours non utilisés.
        12. Accident ou vol. Le client prévient l'agence sans attendre, remplit un constat amiable et fait une déclaration à la police ou à la garde nationale en cas de blessé, de vol ou de désaccord.
        13. Amendes et péages. Ceux de la période de location sont à la charge du client, même s'ils arrivent après le retour.
        14. Annulation. Elle est gratuite jusqu'au délai affiché à la réservation. Après ce délai, l'agence garde la part indiquée au moment de la réservation.
        15. Suivi GPS. La voiture porte un suivi de position. Seule l'agence le voit, pour la sécurité de la voiture, et les positions sont effacées après quelques jours.
        16. Données personnelles. L'agence garde les données du contrat le temps demandé par la loi. Le client peut demander à les consulter et à les corriger.
        17. Litiges. Une réclamation est adressée à l'agence dans les quinze jours qui suivent le retour. À défaut d'accord, les tribunaux tunisiens sont compétents.
        """;

    public const string English = """
        1. Drivers. Only the people named in this contract may drive the car. Each of them shows the original of their licence and of their identity document.
        2. Use. The car stays in Tunisia. It may not be sublet, lent, or used for racing, paid transport, driving lessons or towing.
        3. Driving. The customer follows the traffic rules, does not drive after drinking alcohol or taking anything that reduces attention, and locks the car when leaving it.
        4. Condition of the car. Visible damage at departure is noted together with the customer. The car comes back in the same condition, with its papers, keys and equipment.
        5. Fuel. The car is returned with the same fuel level as at departure. Missing fuel is charged at the rate shown by the agency.
        6. Price and payment. The price covers the booked days, unlimited mileage, compulsory insurance and taxes. The customer pays half or everything to confirm the booking, by bank transfer or at the agency. The rest is paid at the agency, before the keys are handed over.
        7. Extension. It is asked for before the time of return and depends on the car being free. It takes effect once the amendment is signed.
        8. Late return. After the tolerance set by the agency, each started period of 24 hours is due. A car kept without agreement may be reported to the authorities.
        9. Deposit. It is taken at departure and given back at return. The agency may keep part of it for new damage or a missing item, with a written reason and up to the amount of the deposit.
        10. What the insurance does not cover. Tyres, windows, the underside of the car, the interior, lost keys or papers, and any damage caused by an unauthorised driver or a forbidden use are paid by the customer.
        11. Breakdown. The customer stops as soon as a red light comes on and tells the agency. Nothing is repaired without its written agreement. The agency replaces the car if it can, otherwise it refunds the unused days.
        12. Accident or theft. The customer tells the agency at once, fills in an accident report, and reports to the police or the national guard in case of injury, theft or disagreement.
        13. Fines and tolls. Those of the rental period are paid by the customer, even when they arrive after the return.
        14. Cancellation. It is free until the time shown at booking. After that, the agency keeps the share announced at booking.
        15. GPS tracking. The car reports its position. Only the agency sees it, to keep the car safe, and positions are erased after a few days.
        16. Personal data. The agency keeps the contract data for as long as the law requires. The customer may ask to see and correct them.
        17. Disputes. A complaint is sent to the agency within fifteen days after the return. Without an agreement, the Tunisian courts decide.
        """;
}
