<?php
/**
 * Vaka-brygga: tabeller, kryptering och grundfunktioner.
 */
if (!defined('ABSPATH')) { exit; }

function vakab_tabell($namn) {
    global $wpdb;
    return $wpdb->prefix . 'vakab_' . $namn;
}

function vakab_installera() {
    global $wpdb;
    require_once ABSPATH . 'wp-admin/includes/upgrade.php';
    $c = $wpdb->get_charset_collate();
    $a = vakab_tabell('anlaggningar');
    $p = vakab_tabell('personer');
    $j = vakab_tabell('jobb');

    dbDelta("CREATE TABLE $a (
        id bigint(20) unsigned NOT NULL AUTO_INCREMENT,
        namn varchar(190) NOT NULL,
        token_hash char(64) NOT NULL,
        namnformat varchar(190) NOT NULL DEFAULT 'F{forrad} {namn} B{ref}',
        grupp varchar(190) NOT NULL DEFAULT 'Förråd',
        orggrupp varchar(190) NOT NULL DEFAULT 'Förråd',
        pin_langd tinyint(3) unsigned NOT NULL DEFAULT 4,
        senast_sedd datetime NULL,
        bryggstatus longtext NULL,
        skapad datetime NOT NULL,
        PRIMARY KEY  (id)
    ) $c;");

    dbDelta("CREATE TABLE $p (
        id bigint(20) unsigned NOT NULL AUTO_INCREMENT,
        anlaggning_id bigint(20) unsigned NOT NULL,
        ref varchar(64) NOT NULL,
        forrad varchar(32) NOT NULL DEFAULT '',
        namn varchar(190) NOT NULL,
        vaka_namn varchar(190) NOT NULL,
        pin_krypt text NOT NULL,
        tagg varchar(32) NOT NULL DEFAULT '',
        status varchar(20) NOT NULL DEFAULT 'vantar',
        skapad datetime NOT NULL,
        andrad datetime NOT NULL,
        PRIMARY KEY  (id),
        UNIQUE KEY anl_ref (anlaggning_id, ref),
        KEY anl_vaka (anlaggning_id, vaka_namn)
    ) $c;");

    dbDelta("CREATE TABLE $j (
        id bigint(20) unsigned NOT NULL AUTO_INCREMENT,
        anlaggning_id bigint(20) unsigned NOT NULL,
        person_id bigint(20) unsigned NOT NULL,
        typ varchar(20) NOT NULL,
        vaka_namn varchar(190) NOT NULL DEFAULT '',
        status varchar(20) NOT NULL DEFAULT 'vantar',
        forsok int(11) NOT NULL DEFAULT 0,
        fel text NULL,
        info text NULL,
        skapad datetime NOT NULL,
        startad datetime NULL,
        klar datetime NULL,
        PRIMARY KEY  (id),
        KEY anl_status (anlaggning_id, status)
    ) $c;");

    update_option('vakab_db_version', VAKAB_DB_VERSION);
}

function vakab_nu() { return current_time('mysql', true); } // UTC

/* ---------------------------------------------------------------- kryptering av PIN */

function vakab_nyckel() {
    $salt = (defined('AUTH_KEY') ? AUTH_KEY : '') . (defined('SECURE_AUTH_SALT') ? SECURE_AUTH_SALT : '') . 'vakab';
    return hash('sha256', $salt, true);
}

function vakab_kryptera($text) {
    $iv = random_bytes(12);
    $tagg = '';
    $ct = openssl_encrypt((string) $text, 'aes-256-gcm', vakab_nyckel(), OPENSSL_RAW_DATA, $iv, $tagg);
    return base64_encode($iv . $tagg . $ct);
}

function vakab_dekryptera($data) {
    $raw = base64_decode((string) $data, true);
    if ($raw === false || strlen($raw) < 29) { return ''; }
    $iv = substr($raw, 0, 12);
    $tagg = substr($raw, 12, 16);
    $ct = substr($raw, 28);
    $pt = openssl_decrypt($ct, 'aes-256-gcm', vakab_nyckel(), OPENSSL_RAW_DATA, $iv, $tagg);
    return $pt === false ? '' : $pt;
}

/* ---------------------------------------------------------------- validering */

/** Tar bort tecken som skulle förstöra Vakas CSV-import (; | " radbrytningar). */
function vakab_rent_namn($s) {
    $s = (string) $s;
    // Vakas importfil är Windows-1252: byt tecken som inte finns där (t.ex. ł → l)
    if (function_exists('iconv') && $s !== '') {
        $c = @iconv('UTF-8', 'Windows-1252//TRANSLIT//IGNORE', $s);
        if ($c !== false) { $s = iconv('Windows-1252', 'UTF-8', $c); }
    }
    $s = preg_replace('/[;|"\r\n\t?]+/u', ' ', $s);
    $s = preg_replace('/\s+/u', ' ', $s);
    return trim($s);
}

/** Taggnummer: bara siffror, fylls ut med nollor till 14 siffror (som i Vakas export). */
function vakab_normalisera_tagg($tagg) {
    $siffror = preg_replace('/\D+/', '', (string) $tagg);
    if ($siffror === '') { return ''; }
    if (strlen($siffror) > 14) { return new WP_Error('vakab_tagg', 'Taggnumret har fler än 14 siffror.'); }
    return str_pad($siffror, 14, '0', STR_PAD_LEFT);
}

function vakab_validera_pin($pin, $langd) {
    $pin = trim((string) $pin);
    if (!preg_match('/^\d+$/', $pin) || strlen($pin) !== (int) $langd) {
        return new WP_Error('vakab_pin', sprintf('PIN-koden måste vara %d siffror.', (int) $langd));
    }
    return $pin;
}

/** Slumpar en PIN som inte används av någon annan aktiv person på samma anläggning. */
function vakab_generera_pin($anlaggning) {
    global $wpdb;
    $langd = max(4, (int) $anlaggning->pin_langd);
    $upptagna = array();
    $rader = $wpdb->get_col($wpdb->prepare(
        'SELECT pin_krypt FROM ' . vakab_tabell('personer') . " WHERE anlaggning_id = %d AND status <> 'borttagen'",
        $anlaggning->id
    ));
    foreach ($rader as $r) { $upptagna[vakab_dekryptera($r)] = true; }
    $max = (int) str_repeat('9', $langd);
    for ($i = 0; $i < 500; $i++) {
        $pin = str_pad((string) random_int(0, $max), $langd, '0', STR_PAD_LEFT);
        // undvik uppenbart svaga koder
        if (preg_match('/^(\d)\1+$/', $pin) || strpos('01234567890', $pin) !== false || strpos('98765432109', $pin) !== false) { continue; }
        if (!isset($upptagna[$pin])) { return $pin; }
    }
    return new WP_Error('vakab_pin', 'Kunde inte hitta en ledig PIN-kod.');
}

function vakab_vaka_namn($anlaggning, $forrad, $namn, $ref) {
    $format = $anlaggning->namnformat ?: 'F{forrad} {namn} B{ref}';
    $s = strtr($format, array(
        '{forrad}' => vakab_rent_namn($forrad),
        '{namn}'   => vakab_rent_namn($namn),
        '{ref}'    => vakab_rent_namn($ref),
    ));
    $s = vakab_rent_namn($s);
    if (function_exists('mb_substr')) { $s = mb_substr($s, 0, 100); }
    return $s;
}

/* ---------------------------------------------------------------- uppslag */

function vakab_hamta_anlaggning($id) {
    global $wpdb;
    return $wpdb->get_row($wpdb->prepare('SELECT * FROM ' . vakab_tabell('anlaggningar') . ' WHERE id = %d', $id));
}

function vakab_alla_anlaggningar() {
    global $wpdb;
    return $wpdb->get_results('SELECT * FROM ' . vakab_tabell('anlaggningar') . ' ORDER BY namn');
}

function vakab_hamta_person($anlaggning_id, $ref) {
    global $wpdb;
    return $wpdb->get_row($wpdb->prepare(
        'SELECT * FROM ' . vakab_tabell('personer') . ' WHERE anlaggning_id = %d AND ref = %s',
        $anlaggning_id, (string) $ref
    ));
}

function vakab_hamta_person_id($id) {
    global $wpdb;
    return $wpdb->get_row($wpdb->prepare('SELECT * FROM ' . vakab_tabell('personer') . ' WHERE id = %d', $id));
}

function vakab_ar_online($anlaggning) {
    if (empty($anlaggning->senast_sedd)) { return false; }
    return (time() - strtotime($anlaggning->senast_sedd . ' UTC')) < 180;
}

/* ---------------------------------------------------------------- jobb */

/**
 * Lägger ett jobb i kön.
 * - nytt "spara" ersätter väntande "spara" för samma Vaka-namn
 * - nytt "ta_bort" ersätter väntande "spara" för samma Vaka-namn (ingen idé att skapa och sedan ta bort)
 */
function vakab_ny_jobb($person, $typ, $vaka_namn = null) {
    global $wpdb;
    $t = vakab_tabell('jobb');
    $vaka_namn = $vaka_namn === null ? $person->vaka_namn : $vaka_namn;
    $wpdb->query($wpdb->prepare(
        "UPDATE $t SET status = 'ersatt', klar = %s WHERE anlaggning_id = %d AND vaka_namn = %s AND typ = 'spara' AND status = 'vantar'",
        vakab_nu(), $person->anlaggning_id, $vaka_namn
    ));
    $wpdb->insert($t, array(
        'anlaggning_id' => $person->anlaggning_id,
        'person_id'     => $person->id,
        'typ'           => $typ,
        'vaka_namn'     => $vaka_namn,
        'status'        => 'vantar',
        'skapad'        => vakab_nu(),
    ));
    $id = (int) $wpdb->insert_id;
    do_action('vakab_jobb_skapat', $id, $person, $typ);
    return $id;
}

function vakab_senaste_jobb($person_id) {
    global $wpdb;
    return $wpdb->get_row($wpdb->prepare(
        'SELECT * FROM ' . vakab_tabell('jobb') . " WHERE person_id = %d AND status <> 'ersatt' ORDER BY id DESC LIMIT 1",
        $person_id
    ));
}
