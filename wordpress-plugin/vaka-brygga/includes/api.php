<?php
/**
 * Vaka-brygga: funktioner som bokningssystemet (eller adminsidorna) anropar.
 *
 * Exempel från ett bokningstillägg:
 *   $res = vakab_spara_kund(1, 'B1234', '48', 'Anna Andersson');      // PIN slumpas
 *   if (!is_wp_error($res)) { $pin = $res['pin']; }
 *   vakab_satt_tagg(1, 'B1234', '0017634270971');                    // vid utlämning
 *   vakab_ta_bort_kund(1, 'B1234');                                  // när bokningen tar slut
 *
 * Samma sak via actions (om tillägget inte är aktivt händer ingenting):
 *   do_action('vakab_spara_kund', array('anlaggning' => 1, 'ref' => 'B1234', 'forrad' => '48', 'namn' => 'Anna Andersson'));
 *   do_action('vakab_satt_tagg', array('anlaggning' => 1, 'ref' => 'B1234', 'tagg' => '0017634270971'));
 *   do_action('vakab_ta_bort_kund', array('anlaggning' => 1, 'ref' => 'B1234'));
 */
if (!defined('ABSPATH')) { exit; }

/**
 * Skapar eller uppdaterar en kund. Returnerar array('person_id', 'pin', 'vaka_namn', 'jobb_id') eller WP_Error.
 * $pin = null: behåll befintlig PIN, eller slumpa en ny för en ny kund.
 * $tagg = null: behåll befintlig tagg. '' tar bort taggen.
 */
function vakab_spara_kund($anlaggning_id, $ref, $forrad, $namn, $pin = null, $tagg = null) {
    global $wpdb;
    $anl = vakab_hamta_anlaggning($anlaggning_id);
    if (!$anl) { return new WP_Error('vakab_anlaggning', 'Okänd anläggning.'); }
    $ref = vakab_rent_namn($ref);
    $namn = vakab_rent_namn($namn);
    $forrad = vakab_rent_namn($forrad);
    if ($ref === '') { return new WP_Error('vakab_ref', 'Bokningsnummer saknas.'); }
    if ($namn === '') { return new WP_Error('vakab_namn', 'Namn saknas.'); }

    $befintlig = vakab_hamta_person($anl->id, $ref);
    if ($befintlig && $befintlig->status === 'borttagen') { $befintlig = null; $ny_efter_borttag = true; }

    if ($pin === null || $pin === '') {
        $pin = $befintlig ? vakab_dekryptera($befintlig->pin_krypt) : vakab_generera_pin($anl);
    } else {
        $pin = vakab_validera_pin($pin, $anl->pin_langd);
    }
    if (is_wp_error($pin)) { return $pin; }

    if ($tagg === null) {
        $tagg = $befintlig ? $befintlig->tagg : '';
    } else {
        $tagg = vakab_normalisera_tagg($tagg);
        if (is_wp_error($tagg)) { return $tagg; }
    }
    if ($tagg !== '') {
        $krock = $wpdb->get_var($wpdb->prepare(
            'SELECT ref FROM ' . vakab_tabell('personer') . " WHERE anlaggning_id = %d AND tagg = %s AND ref <> %s AND status <> 'borttagen'",
            $anl->id, $tagg, $ref
        ));
        if ($krock) { return new WP_Error('vakab_tagg', sprintf('Taggen används redan av bokning %s.', $krock)); }
    }

    $vaka_namn = vakab_vaka_namn($anl, $forrad, $namn, $ref);
    $nu = vakab_nu();
    $t = vakab_tabell('personer');

    if ($befintlig) {
        $gammalt_namn = $befintlig->vaka_namn;
        $wpdb->update($t, array(
            'forrad' => $forrad, 'namn' => $namn, 'vaka_namn' => $vaka_namn,
            'pin_krypt' => vakab_kryptera($pin), 'tagg' => $tagg, 'status' => 'vantar', 'andrad' => $nu,
        ), array('id' => $befintlig->id));
        $person = vakab_hamta_person_id($befintlig->id);
        if ($gammalt_namn !== $vaka_namn) {
            // Vaka känner igen personer på namnet: ta bort det gamla namnet först
            vakab_ny_jobb($person, 'ta_bort', $gammalt_namn);
        }
    } else {
        // återanvänd raden om bokningen tagits bort tidigare
        $wpdb->delete($t, array('anlaggning_id' => $anl->id, 'ref' => $ref, 'status' => 'borttagen'));
        $wpdb->insert($t, array(
            'anlaggning_id' => $anl->id, 'ref' => $ref, 'forrad' => $forrad, 'namn' => $namn,
            'vaka_namn' => $vaka_namn, 'pin_krypt' => vakab_kryptera($pin), 'tagg' => $tagg,
            'status' => 'vantar', 'skapad' => $nu, 'andrad' => $nu,
        ));
        if (!$wpdb->insert_id) { return new WP_Error('vakab_db', 'Kunde inte spara personen.'); }
        $person = vakab_hamta_person_id($wpdb->insert_id);
    }
    $jobb_id = vakab_ny_jobb($person, 'spara');
    return array('person_id' => (int) $person->id, 'pin' => $pin, 'vaka_namn' => $vaka_namn, 'jobb_id' => $jobb_id);
}

/** Sätter taggnummer på en befintlig kund (vid utlämning). '' tar bort taggen. */
function vakab_satt_tagg($anlaggning_id, $ref, $tagg) {
    $p = vakab_hamta_person($anlaggning_id, $ref);
    if (!$p || $p->status === 'borttagen') { return new WP_Error('vakab_ref', 'Kunden finns inte.'); }
    return vakab_spara_kund($anlaggning_id, $ref, $p->forrad, $p->namn, null, $tagg);
}

/** Byter PIN. $pin = null slumpar en ny. */
function vakab_ny_pin($anlaggning_id, $ref, $pin = null) {
    $p = vakab_hamta_person($anlaggning_id, $ref);
    if (!$p || $p->status === 'borttagen') { return new WP_Error('vakab_ref', 'Kunden finns inte.'); }
    if ($pin === null) {
        $pin = vakab_generera_pin(vakab_hamta_anlaggning($anlaggning_id));
        if (is_wp_error($pin)) { return $pin; }
    }
    return vakab_spara_kund($anlaggning_id, $ref, $p->forrad, $p->namn, $pin, null);
}

/** Tar bort kunden ur Vaka (personen raderas, spärras aldrig). */
function vakab_ta_bort_kund($anlaggning_id, $ref) {
    global $wpdb;
    $p = vakab_hamta_person($anlaggning_id, $ref);
    if (!$p) { return new WP_Error('vakab_ref', 'Kunden finns inte.'); }
    if ($p->status === 'borttagen') { return array('person_id' => (int) $p->id, 'jobb_id' => 0); }
    $wpdb->update(vakab_tabell('personer'), array('status' => 'tas_bort', 'andrad' => vakab_nu()), array('id' => $p->id));
    $jobb_id = vakab_ny_jobb($p, 'ta_bort');
    return array('person_id' => (int) $p->id, 'jobb_id' => $jobb_id);
}

/** Status för en kund: vantar | aktiv | tas_bort | borttagen | fel, plus senaste jobbet. */
function vakab_kund_status($anlaggning_id, $ref) {
    $p = vakab_hamta_person($anlaggning_id, $ref);
    if (!$p) { return null; }
    $j = vakab_senaste_jobb($p->id);
    return array(
        'ref' => $p->ref, 'forrad' => $p->forrad, 'namn' => $p->namn, 'vaka_namn' => $p->vaka_namn,
        'tagg' => $p->tagg, 'status' => $p->status,
        'jobb' => $j ? array('id' => (int) $j->id, 'typ' => $j->typ, 'status' => $j->status, 'fel' => $j->fel, 'klar' => $j->klar) : null,
    );
}

/* Actions för bokningssystem som inte vill bero direkt på funktionerna ovan. */
add_action('vakab_spara_kund', function ($a) {
    $a = wp_parse_args($a, array('anlaggning' => 0, 'ref' => '', 'forrad' => '', 'namn' => '', 'pin' => null, 'tagg' => null));
    $r = vakab_spara_kund($a['anlaggning'], $a['ref'], $a['forrad'], $a['namn'], $a['pin'], $a['tagg']);
    do_action('vakab_spara_kund_resultat', $r, $a);
});
add_action('vakab_satt_tagg', function ($a) {
    $r = vakab_satt_tagg($a['anlaggning'] ?? 0, $a['ref'] ?? '', $a['tagg'] ?? '');
    do_action('vakab_satt_tagg_resultat', $r, $a);
});
add_action('vakab_ta_bort_kund', function ($a) {
    $r = vakab_ta_bort_kund($a['anlaggning'] ?? 0, $a['ref'] ?? '');
    do_action('vakab_ta_bort_kund_resultat', $r, $a);
});
