<?php
/**
 * Vaka-brygga: adminsidor.
 */
if (!defined('ABSPATH')) { exit; }

add_action('admin_menu', function () {
    add_menu_page('Vaka-brygga', 'Vaka-brygga', VAKAB_CAP, 'vakab', 'vakab_sida_personer', 'dashicons-lock', 58);
    add_submenu_page('vakab', 'Personer', 'Personer', VAKAB_CAP, 'vakab', 'vakab_sida_personer');
    add_submenu_page('vakab', 'Kö och logg', 'Kö och logg', VAKAB_CAP, 'vakab-ko', 'vakab_sida_ko');
    add_submenu_page('vakab', 'Anläggningar', 'Anläggningar', VAKAB_CAP, 'vakab-anlaggningar', 'vakab_sida_anlaggningar');
});

/* ---------------------------------------------------------------- hjälp */

function vakab_url($sida, $extra = array()) {
    return add_query_arg(array_merge(array('page' => $sida), $extra), admin_url('admin.php'));
}

function vakab_meddelande() {
    if (!empty($_GET['vakab_ok'])) {
        echo '<div class="notice notice-success is-dismissible"><p>' . esc_html(wp_unslash($_GET['vakab_ok'])) . '</p></div>';
    }
    if (!empty($_GET['vakab_fel'])) {
        echo '<div class="notice notice-error is-dismissible"><p>' . esc_html(wp_unslash($_GET['vakab_fel'])) . '</p></div>';
    }
}

function vakab_tillbaka($sida, $extra, $ok = '', $fel = '') {
    if ($ok !== '') { $extra['vakab_ok'] = rawurlencode($ok); }
    if ($fel !== '') { $extra['vakab_fel'] = rawurlencode($fel); }
    wp_safe_redirect(vakab_url($sida, $extra));
    exit;
}

function vakab_krav($nonce) {
    if (!current_user_can(VAKAB_CAP)) { wp_die('Behörighet saknas.'); }
    check_admin_referer($nonce);
}

function vakab_vald_anlaggning() {
    $alla = vakab_alla_anlaggningar();
    if (!$alla) { return null; }
    $id = isset($_GET['anl']) ? (int) $_GET['anl'] : (int) get_user_meta(get_current_user_id(), 'vakab_anl', true);
    foreach ($alla as $a) { if ((int) $a->id === $id) { update_user_meta(get_current_user_id(), 'vakab_anl', $id); return $a; } }
    return $alla[0];
}

function vakab_anlaggningsval($sida, $vald) {
    $alla = vakab_alla_anlaggningar();
    if (count($alla) < 2) { return; }
    echo '<form method="get" style="margin:12px 0"><input type="hidden" name="page" value="' . esc_attr($sida) . '">';
    echo '<label>Anläggning: <select name="anl" onchange="this.form.submit()">';
    foreach ($alla as $a) {
        printf('<option value="%d"%s>%s</option>', $a->id, selected($a->id, $vald->id, false), esc_html($a->namn));
    }
    echo '</select></label></form>';
}

function vakab_statusetikett($status) {
    $map = array(
        'vantar' => array('Väntar på bryggan', '#996800'),
        'pagar' => array('Pågår', '#996800'),
        'aktiv' => array('Aktiv i Vaka', '#007017'),
        'klar' => array('Klar', '#007017'),
        'tas_bort' => array('Tas bort', '#996800'),
        'borttagen' => array('Borttagen', '#646970'),
        'fel' => array('Fel', '#b32d2e'),
        'ersatt' => array('Ersatt av nyare', '#646970'),
    );
    $m = $map[$status] ?? array($status, '#646970');
    return '<span style="color:' . $m[1] . ';font-weight:600">' . esc_html($m[0]) . '</span>';
}

function vakab_bryggstatus($anl) {
    if (vakab_ar_online($anl)) {
        $s = json_decode((string) $anl->bryggstatus, true);
        $extra = is_array($s) && !empty($s['vaka']) ? ' – Vaka: ' . esc_html($s['vaka']) : '';
        return '<span style="color:#007017;font-weight:600">● Bryggan är online</span>' . $extra;
    }
    $sedd = $anl->senast_sedd ? get_date_from_gmt($anl->senast_sedd, 'Y-m-d H:i') : 'aldrig';
    return '<span style="color:#b32d2e;font-weight:600">● Bryggan är offline</span> (senast sedd ' . esc_html($sedd) . '). Ändringar väntar i kön tills den är igång.';
}

/* ---------------------------------------------------------------- Personer */

function vakab_sida_personer() {
    global $wpdb;
    $anl = vakab_vald_anlaggning();
    echo '<div class="wrap"><h1>Vaka-brygga – Personer</h1>';
    vakab_meddelande();
    if (!$anl) {
        echo '<p>Skapa först en anläggning under <a href="' . esc_url(vakab_url('vakab-anlaggningar')) . '">Anläggningar</a>.</p></div>';
        return;
    }
    vakab_anlaggningsval('vakab', $anl);
    echo '<p><strong>' . esc_html($anl->namn) . ':</strong> ' . vakab_bryggstatus($anl) . '</p>';

    // visa PIN efter att den skapats eller begärts
    $visa_pin = get_transient('vakab_visa_pin_' . get_current_user_id());
    if ($visa_pin) {
        delete_transient('vakab_visa_pin_' . get_current_user_id());
        printf('<div class="notice notice-info"><p>PIN-kod för <strong>%s</strong>: <code style="font-size:1.4em">%s</code></p></div>',
            esc_html($visa_pin['namn']), esc_html($visa_pin['pin']));
    }

    // ny kund
    echo '<h2>Ny kund</h2><form method="post" action="' . esc_url(admin_url('admin-post.php')) . '">';
    wp_nonce_field('vakab_ny');
    echo '<input type="hidden" name="action" value="vakab_ny"><input type="hidden" name="anl" value="' . (int) $anl->id . '">';
    echo '<table class="form-table" role="presentation">
        <tr><th><label for="vakab_ref">Bokningsnummer</label></th><td><input id="vakab_ref" name="ref" required class="regular-text"></td></tr>
        <tr><th><label for="vakab_forrad">Förråd</label></th><td><input id="vakab_forrad" name="forrad" class="small-text"></td></tr>
        <tr><th><label for="vakab_namn">Namn</label></th><td><input id="vakab_namn" name="namn" required class="regular-text"></td></tr>
        <tr><th><label for="vakab_pin">PIN-kod</label></th><td><input id="vakab_pin" name="pin" inputmode="numeric" pattern="\d{' . (int) $anl->pin_langd . '}" class="small-text" autocomplete="off"> <span class="description">Lämna tomt för att slumpa en ledig kod (' . (int) $anl->pin_langd . ' siffror).</span></td></tr>
        <tr><th><label for="vakab_tagg">Tagg</label></th><td><input id="vakab_tagg" name="tagg" inputmode="numeric" class="regular-text" autocomplete="off"> <span class="description">Kan lämnas tomt och fyllas i vid utlämning.</span></td></tr>
    </table>';
    submit_button('Lägg till i Vaka');
    echo '</form>';

    // lista
    $sok = isset($_GET['s']) ? sanitize_text_field(wp_unslash($_GET['s'])) : '';
    $visa_borttagna = !empty($_GET['borttagna']);
    $sql = 'SELECT * FROM ' . vakab_tabell('personer') . ' WHERE anlaggning_id = %d';
    $args = array($anl->id);
    if (!$visa_borttagna) { $sql .= " AND status <> 'borttagen'"; }
    if ($sok !== '') {
        $sql .= ' AND (ref LIKE %s OR namn LIKE %s OR forrad LIKE %s OR tagg LIKE %s)';
        $like = '%' . $wpdb->esc_like($sok) . '%';
        array_push($args, $like, $like, $like, $like);
    }
    $sql .= ' ORDER BY id DESC LIMIT 500';
    $rader = $wpdb->get_results($wpdb->prepare($sql, $args));

    echo '<h2>Kunder</h2><form method="get"><input type="hidden" name="page" value="vakab"><input type="hidden" name="anl" value="' . (int) $anl->id . '">';
    echo '<input type="search" name="s" value="' . esc_attr($sok) . '" placeholder="Sök bokning, namn, förråd, tagg"> ';
    echo '<label><input type="checkbox" name="borttagna" value="1"' . checked($visa_borttagna, true, false) . '> Visa borttagna</label> ';
    submit_button('Sök', 'secondary', '', false);
    echo '</form>';

    echo '<table class="widefat striped" style="margin-top:8px"><thead><tr>
        <th>Bokning</th><th>Förråd</th><th>Namn i Vaka</th><th>Tagg</th><th>Status</th><th>Senaste ändring</th><th style="width:420px">Åtgärder</th>
    </tr></thead><tbody>';
    if (!$rader) { echo '<tr><td colspan="7">Inga kunder.</td></tr>'; }
    foreach ($rader as $p) {
        $j = vakab_senaste_jobb($p->id);
        $jtext = $j ? vakab_statusetikett($j->status) . ($j->fel ? '<br><small style="color:#b32d2e">' . esc_html($j->fel) . '</small>' : '') : '';
        echo '<tr>';
        echo '<td>' . esc_html($p->ref) . '</td><td>' . esc_html($p->forrad) . '</td><td>' . esc_html($p->vaka_namn) . '</td>';
        echo '<td><code>' . esc_html($p->tagg ?: '–') . '</code></td>';
        echo '<td>' . vakab_statusetikett($p->status) . '</td><td>' . $jtext . '</td><td>';
        if ($p->status !== 'borttagen') {
            $bas = admin_url('admin-post.php');
            // tagg
            echo '<form method="post" action="' . esc_url($bas) . '" style="display:inline-block;margin:0 6px 4px 0">';
            wp_nonce_field('vakab_tagg_' . $p->id);
            echo '<input type="hidden" name="action" value="vakab_tagg"><input type="hidden" name="id" value="' . (int) $p->id . '">';
            echo '<input name="tagg" placeholder="Taggnummer" inputmode="numeric" size="14" value="' . esc_attr($p->tagg) . '"> ';
            echo '<button class="button">Spara tagg</button></form>';
            // visa / ny pin / ta bort
            foreach (array(
                array('vakab_visa_pin', 'Visa PIN', ''),
                array('vakab_ny_pin', 'Ny PIN', 'Slumpa en ny PIN-kod? Den gamla slutar fungera.'),
                array('vakab_ta_bort', 'Ta bort', 'Ta bort ' . $p->vaka_namn . ' ur Vaka? Personen raderas och kan inte längre komma in.'),
            ) as $k) {
                echo '<form method="post" action="' . esc_url($bas) . '" style="display:inline-block;margin:0 4px 4px 0"'
                    . ($k[2] ? ' onsubmit="return confirm(' . esc_attr(wp_json_encode($k[2])) . ')"' : '') . '>';
                wp_nonce_field($k[0] . '_' . $p->id);
                echo '<input type="hidden" name="action" value="' . esc_attr($k[0]) . '"><input type="hidden" name="id" value="' . (int) $p->id . '">';
                echo '<button class="button' . ($k[0] === 'vakab_ta_bort' ? ' button-link-delete' : '') . '">' . esc_html($k[1]) . '</button></form>';
            }
            if ($p->status === 'fel') {
                echo '<form method="post" action="' . esc_url($bas) . '" style="display:inline-block">';
                wp_nonce_field('vakab_igen_' . $p->id);
                echo '<input type="hidden" name="action" value="vakab_igen"><input type="hidden" name="id" value="' . (int) $p->id . '">';
                echo '<button class="button">Försök igen</button></form>';
            }
        }
        echo '</td></tr>';
    }
    echo '</tbody></table></div>';
}

add_action('admin_post_vakab_ny', function () {
    vakab_krav('vakab_ny');
    $anl = (int) ($_POST['anl'] ?? 0);
    $pin = isset($_POST['pin']) && $_POST['pin'] !== '' ? sanitize_text_field(wp_unslash($_POST['pin'])) : null;
    $tagg = isset($_POST['tagg']) && $_POST['tagg'] !== '' ? sanitize_text_field(wp_unslash($_POST['tagg'])) : null;
    $ref = sanitize_text_field(wp_unslash($_POST['ref'] ?? ''));
    if (vakab_hamta_person($anl, $ref) && vakab_hamta_person($anl, $ref)->status !== 'borttagen') {
        vakab_tillbaka('vakab', array('anl' => $anl), '', 'Bokningsnumret finns redan. Ändra tagg eller PIN i listan i stället.');
    }
    $r = vakab_spara_kund($anl, $ref, sanitize_text_field(wp_unslash($_POST['forrad'] ?? '')),
        sanitize_text_field(wp_unslash($_POST['namn'] ?? '')), $pin, $tagg);
    if (is_wp_error($r)) { vakab_tillbaka('vakab', array('anl' => $anl), '', $r->get_error_message()); }
    set_transient('vakab_visa_pin_' . get_current_user_id(), array('namn' => $r['vaka_namn'], 'pin' => $r['pin']), 120);
    vakab_tillbaka('vakab', array('anl' => $anl), 'Kunden lades i kön och förs in i Vaka av bryggan.');
});

function vakab_person_fran_post($nonce_prefix) {
    $id = (int) ($_POST['id'] ?? 0);
    vakab_krav($nonce_prefix . '_' . $id);
    $p = vakab_hamta_person_id($id);
    if (!$p) { vakab_tillbaka('vakab', array(), '', 'Kunden finns inte.'); }
    return $p;
}

add_action('admin_post_vakab_tagg', function () {
    $p = vakab_person_fran_post('vakab_tagg');
    $r = vakab_satt_tagg($p->anlaggning_id, $p->ref, sanitize_text_field(wp_unslash($_POST['tagg'] ?? '')));
    if (is_wp_error($r)) { vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id), '', $r->get_error_message()); }
    vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id), 'Taggen lades i kön för ' . $p->vaka_namn . '.');
});

add_action('admin_post_vakab_visa_pin', function () {
    $p = vakab_person_fran_post('vakab_visa_pin');
    set_transient('vakab_visa_pin_' . get_current_user_id(), array('namn' => $p->vaka_namn, 'pin' => vakab_dekryptera($p->pin_krypt)), 120);
    vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id));
});

add_action('admin_post_vakab_ny_pin', function () {
    $p = vakab_person_fran_post('vakab_ny_pin');
    $r = vakab_ny_pin($p->anlaggning_id, $p->ref);
    if (is_wp_error($r)) { vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id), '', $r->get_error_message()); }
    set_transient('vakab_visa_pin_' . get_current_user_id(), array('namn' => $r['vaka_namn'], 'pin' => $r['pin']), 120);
    vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id), 'Ny PIN lades i kön.');
});

add_action('admin_post_vakab_ta_bort', function () {
    $p = vakab_person_fran_post('vakab_ta_bort');
    $r = vakab_ta_bort_kund($p->anlaggning_id, $p->ref);
    if (is_wp_error($r)) { vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id), '', $r->get_error_message()); }
    vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id), $p->vaka_namn . ' tas bort ur Vaka av bryggan.');
});

add_action('admin_post_vakab_igen', function () {
    $p = vakab_person_fran_post('vakab_igen');
    $j = vakab_senaste_jobb($p->id);
    if ($j && $j->typ === 'ta_bort') { vakab_ta_bort_kund($p->anlaggning_id, $p->ref); }
    else { vakab_spara_kund($p->anlaggning_id, $p->ref, $p->forrad, $p->namn); }
    vakab_tillbaka('vakab', array('anl' => $p->anlaggning_id), 'Lades i kön igen.');
});

/* ---------------------------------------------------------------- Kö och logg */

function vakab_sida_ko() {
    global $wpdb;
    $anl = vakab_vald_anlaggning();
    echo '<div class="wrap"><h1>Vaka-brygga – Kö och logg</h1>';
    vakab_meddelande();
    if (!$anl) { echo '<p>Ingen anläggning ännu.</p></div>'; return; }
    vakab_anlaggningsval('vakab-ko', $anl);
    echo '<p><strong>' . esc_html($anl->namn) . ':</strong> ' . vakab_bryggstatus($anl) . '</p>';
    $s = json_decode((string) $anl->bryggstatus, true);
    if (is_array($s) && $s) {
        echo '<details><summary>Senaste rapport från bryggan</summary><pre>' . esc_html(wp_json_encode($s, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE)) . '</pre></details>';
    }
    $rader = $wpdb->get_results($wpdb->prepare(
        'SELECT * FROM ' . vakab_tabell('jobb') . ' WHERE anlaggning_id = %d ORDER BY id DESC LIMIT 200', $anl->id
    ));
    echo '<table class="widefat striped" style="margin-top:8px"><thead><tr><th>#</th><th>Skapad</th><th>Åtgärd</th><th>Namn i Vaka</th><th>Status</th><th>Försök</th><th>Klar</th><th>Fel / info</th></tr></thead><tbody>';
    if (!$rader) { echo '<tr><td colspan="8">Kön är tom.</td></tr>'; }
    foreach ($rader as $j) {
        printf('<tr><td>%d</td><td>%s</td><td>%s</td><td>%s</td><td>%s</td><td>%d</td><td>%s</td><td>%s</td></tr>',
            $j->id, esc_html(get_date_from_gmt($j->skapad, 'Y-m-d H:i:s')),
            $j->typ === 'spara' ? 'Lägg till / uppdatera' : 'Ta bort',
            esc_html($j->vaka_namn), vakab_statusetikett($j->status), (int) $j->forsok,
            $j->klar ? esc_html(get_date_from_gmt($j->klar, 'Y-m-d H:i:s')) : '',
            esc_html(trim($j->fel . ' ' . $j->info)));
    }
    echo '</tbody></table></div>';
}

/* ---------------------------------------------------------------- Anläggningar */

function vakab_sida_anlaggningar() {
    echo '<div class="wrap"><h1>Vaka-brygga – Anläggningar</h1>';
    vakab_meddelande();

    $ny = get_transient('vakab_ny_nyckel_' . get_current_user_id());
    if ($ny) {
        delete_transient('vakab_ny_nyckel_' . get_current_user_id());
        echo '<div class="notice notice-warning"><p><strong>Spara de här uppgifterna nu – nyckeln visas bara en gång.</strong> Ange dem när du installerar bryggan på datorn vid anläggningen.</p>';
        echo '<pre style="background:#fff;padding:10px;border:1px solid #ccd0d4">';
        echo 'Webbplats:     ' . esc_html(home_url('/')) . "\n";
        echo 'Anläggning-ID: ' . (int) $ny['id'] . "\n";
        echo 'Nyckel:        ' . esc_html($ny['nyckel']);
        echo '</pre></div>';
    }

    echo '<table class="widefat striped"><thead><tr><th>ID</th><th>Namn</th><th>Brygga</th><th>Namnformat i Vaka</th><th>Grupp</th><th>Org.grupp</th><th>PIN</th><th></th></tr></thead><tbody>';
    $alla = vakab_alla_anlaggningar();
    if (!$alla) { echo '<tr><td colspan="8">Inga anläggningar ännu.</td></tr>'; }
    foreach ($alla as $a) {
        echo '<tr><td>' . (int) $a->id . '</td><td>' . esc_html($a->namn) . '</td><td>' . vakab_bryggstatus($a) . '</td>';
        echo '<td><code>' . esc_html($a->namnformat) . '</code></td><td>' . esc_html($a->grupp) . '</td><td>' . esc_html($a->orggrupp) . '</td><td>' . (int) $a->pin_langd . ' siffror</td><td>';
        echo '<form method="post" action="' . esc_url(admin_url('admin-post.php')) . '" onsubmit="return confirm(\'Skapa ny nyckel? Bryggan slutar fungera tills den nya nyckeln matas in.\')">';
        wp_nonce_field('vakab_nyckel_' . $a->id);
        echo '<input type="hidden" name="action" value="vakab_nyckel"><input type="hidden" name="id" value="' . (int) $a->id . '"><button class="button">Ny nyckel</button></form>';
        echo '</td></tr>';
    }
    echo '</tbody></table>';

    echo '<h2>Ny anläggning</h2><form method="post" action="' . esc_url(admin_url('admin-post.php')) . '">';
    wp_nonce_field('vakab_ny_anl');
    echo '<input type="hidden" name="action" value="vakab_ny_anl"><table class="form-table" role="presentation">
        <tr><th><label for="vakab_anamn">Namn</label></th><td><input id="vakab_anamn" name="namn" required class="regular-text" placeholder="t.ex. City förrådet Väsby"></td></tr>
        <tr><th><label for="vakab_format">Namnformat i Vaka</label></th><td><input id="vakab_format" name="namnformat" class="regular-text" value="F{forrad} {namn} B{ref}"><p class="description">{forrad}, {namn} och {ref} (bokningsnummer) byts ut. Namnet måste vara unikt, eftersom Vaka känner igen personer på namnet – behåll därför {ref}.</p></td></tr>
        <tr><th><label for="vakab_grupp">Behörighetsgrupp</label></th><td><input id="vakab_grupp" name="grupp" class="regular-text" value="Förråd"><p class="description">Måste finnas i Vaka med exakt samma namn.</p></td></tr>
        <tr><th><label for="vakab_org">Organisationsgrupp</label></th><td><input id="vakab_org" name="orggrupp" class="regular-text" value="Förråd"></td></tr>
        <tr><th><label for="vakab_pinl">PIN-längd</label></th><td><input id="vakab_pinl" name="pin_langd" type="number" min="4" max="8" value="4" class="small-text"></td></tr>
    </table>';
    submit_button('Skapa anläggning');
    echo '</form></div>';
}

function vakab_skapa_nyckel() {
    return rtrim(strtr(base64_encode(random_bytes(32)), '+/', '-_'), '=');
}

add_action('admin_post_vakab_ny_anl', function () {
    global $wpdb;
    vakab_krav('vakab_ny_anl');
    $nyckel = vakab_skapa_nyckel();
    $format = vakab_rent_namn(wp_unslash($_POST['namnformat'] ?? '')) ?: 'F{forrad} {namn} B{ref}';
    if (strpos($format, '{ref}') === false) {
        vakab_tillbaka('vakab-anlaggningar', array(), '', 'Namnformatet måste innehålla {ref}, annars kan namnen krocka i Vaka.');
    }
    $wpdb->insert(vakab_tabell('anlaggningar'), array(
        'namn'       => sanitize_text_field(wp_unslash($_POST['namn'] ?? 'Anläggning')),
        'token_hash' => hash('sha256', $nyckel),
        'namnformat' => $format,
        'grupp'      => vakab_rent_namn(wp_unslash($_POST['grupp'] ?? 'Förråd')),
        'orggrupp'   => vakab_rent_namn(wp_unslash($_POST['orggrupp'] ?? 'Förråd')),
        'pin_langd'  => max(4, min(8, (int) ($_POST['pin_langd'] ?? 4))),
        'skapad'     => vakab_nu(),
    ));
    set_transient('vakab_ny_nyckel_' . get_current_user_id(), array('id' => $wpdb->insert_id, 'nyckel' => $nyckel), 300);
    vakab_tillbaka('vakab-anlaggningar', array(), 'Anläggningen skapades.');
});

add_action('admin_post_vakab_nyckel', function () {
    global $wpdb;
    $id = (int) ($_POST['id'] ?? 0);
    vakab_krav('vakab_nyckel_' . $id);
    $nyckel = vakab_skapa_nyckel();
    $wpdb->update(vakab_tabell('anlaggningar'), array('token_hash' => hash('sha256', $nyckel)), array('id' => $id));
    set_transient('vakab_ny_nyckel_' . get_current_user_id(), array('id' => $id, 'nyckel' => $nyckel), 300);
    vakab_tillbaka('vakab-anlaggningar', array(), 'Ny nyckel skapad.');
});
