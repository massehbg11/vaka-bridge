<?php
/**
 * Vaka-brygga: REST-gränssnitt.
 *
 * Bryggan (en per anläggning) autentiserar med rubrikerna
 *   X-Vaka-Anlaggning: <id>
 *   Authorization: Bearer <nyckel>
 *   POST /wp-json/vaka-brygga/v1/brygga/hamta     {"status": {...}}  -> {"jobb": [...]}
 *   POST /wp-json/vaka-brygga/v1/brygga/resultat  {"id": 1, "ok": true, "fel": "", "permanent": false, "info": ""}
 *
 * Andra system (t.ex. ett bokningssystem på en annan server) använder WordPress
 * applikationslösenord för en administratör:
 *   GET  /wp-json/vaka-brygga/v1/kunder?anlaggning=1
 *   GET  /wp-json/vaka-brygga/v1/kund?anlaggning=1&ref=B1234
 *   POST /wp-json/vaka-brygga/v1/kund           {"anlaggning":1,"ref":"B1234","forrad":"48","namn":"Anna Andersson","pin":null,"tagg":null}
 *   POST /wp-json/vaka-brygga/v1/kund/tagg      {"anlaggning":1,"ref":"B1234","tagg":"17634270971"}
 *   POST /wp-json/vaka-brygga/v1/kund/ta-bort   {"anlaggning":1,"ref":"B1234"}
 */
if (!defined('ABSPATH')) { exit; }

const VAKAB_MAX_FORSOK = 5;
const VAKAB_JOBB_TIMEOUT_MIN = 15;

add_action('rest_api_init', function () {
    $ns = 'vaka-brygga/v1';

    register_rest_route($ns, '/brygga/hamta', array(
        'methods' => 'POST', 'callback' => 'vakab_rest_hamta', 'permission_callback' => 'vakab_rest_brygga_auth',
    ));
    register_rest_route($ns, '/brygga/ping', array(
        'methods' => 'POST', 'callback' => 'vakab_rest_ping', 'permission_callback' => 'vakab_rest_brygga_auth',
    ));
    register_rest_route($ns, '/brygga/resultat', array(
        'methods' => 'POST', 'callback' => 'vakab_rest_resultat', 'permission_callback' => 'vakab_rest_brygga_auth',
    ));

    $admin = function () { return current_user_can(VAKAB_CAP); };
    register_rest_route($ns, '/kunder', array(
        'methods' => 'GET', 'callback' => 'vakab_rest_kunder', 'permission_callback' => $admin,
    ));
    register_rest_route($ns, '/kund', array(
        array('methods' => 'GET', 'callback' => 'vakab_rest_kund_status', 'permission_callback' => $admin),
        array('methods' => 'POST', 'callback' => 'vakab_rest_kund_spara', 'permission_callback' => $admin),
    ));
    register_rest_route($ns, '/kund/tagg', array(
        'methods' => 'POST', 'callback' => 'vakab_rest_kund_tagg', 'permission_callback' => $admin,
    ));
    register_rest_route($ns, '/kund/ta-bort', array(
        'methods' => 'POST', 'callback' => 'vakab_rest_kund_ta_bort', 'permission_callback' => $admin,
    ));
});

/* ---------------------------------------------------------------- bryggan */

function vakab_rest_brygga_auth(WP_REST_Request $req) {
    $id = (int) $req->get_header('x_vaka_anlaggning');
    $auth = (string) $req->get_header('authorization');
    if (!$id || stripos($auth, 'Bearer ') !== 0) {
        return new WP_Error('vakab_auth', 'Saknar anläggning eller nyckel.', array('status' => 401));
    }
    $token = trim(substr($auth, 7));
    $anl = vakab_hamta_anlaggning($id);
    if (!$anl || !hash_equals($anl->token_hash, hash('sha256', $token))) {
        return new WP_Error('vakab_auth', 'Fel nyckel.', array('status' => 403));
    }
    $req->set_param('_vakab_anlaggning', $anl);
    return true;
}

/** Anslutningstest och statusrapport utan att hämta jobb. */
function vakab_rest_ping(WP_REST_Request $req) {
    global $wpdb;
    $anl = $req->get_param('_vakab_anlaggning');
    $status = $req->get_param('status');
    $wpdb->update(vakab_tabell('anlaggningar'), array(
        'senast_sedd' => vakab_nu(),
        'bryggstatus' => is_array($status) ? wp_json_encode($status) : null,
    ), array('id' => $anl->id));
    $vantar = (int) $wpdb->get_var($wpdb->prepare(
        'SELECT COUNT(*) FROM ' . vakab_tabell('jobb') . " WHERE anlaggning_id = %d AND status = 'vantar'", $anl->id
    ));
    return array('ok' => true, 'anlaggning' => $anl->namn, 'vantande_jobb' => $vantar);
}

function vakab_rest_hamta(WP_REST_Request $req) {
    global $wpdb;
    $anl = $req->get_param('_vakab_anlaggning');
    $jt = vakab_tabell('jobb');
    $nu = vakab_nu();

    $status = $req->get_param('status');
    $wpdb->update(vakab_tabell('anlaggningar'), array(
        'senast_sedd' => $nu,
        'bryggstatus' => is_array($status) ? wp_json_encode($status) : null,
    ), array('id' => $anl->id));

    // jobb som fastnat (bryggan dog mitt i) läggs tillbaka i kön
    $wpdb->query($wpdb->prepare(
        "UPDATE $jt SET status = 'vantar', fel = 'Avbröts (tidsgräns), försöker igen' WHERE anlaggning_id = %d AND status = 'pagar' AND startad < %s",
        $anl->id, gmdate('Y-m-d H:i:s', time() - VAKAB_JOBB_TIMEOUT_MIN * 60)
    ));

    // ett jobb i taget, äldst först: ordningen spelar roll (t.ex. ta bort gammalt namn före nytt)
    $j = $wpdb->get_row($wpdb->prepare(
        "SELECT * FROM $jt WHERE anlaggning_id = %d AND status = 'vantar' ORDER BY id ASC LIMIT 1", $anl->id
    ));
    if (!$j) { return array('jobb' => array()); }

    $p = vakab_hamta_person_id($j->person_id);
    $wpdb->update($jt, array('status' => 'pagar', 'startad' => $nu, 'forsok' => (int) $j->forsok + 1), array('id' => $j->id));

    $ut = array('id' => (int) $j->id, 'typ' => $j->typ, 'vaka_namn' => $j->vaka_namn, 'forsok' => (int) $j->forsok + 1);
    if ($j->typ === 'spara') {
        if (!$p) {
            $wpdb->update($jt, array('status' => 'fel', 'fel' => 'Personen saknas', 'klar' => $nu), array('id' => $j->id));
            return array('jobb' => array());
        }
        $ut += array(
            'pin'      => vakab_dekryptera($p->pin_krypt),
            'tagg'     => $p->tagg,
            'grupp'    => $anl->grupp,
            'orggrupp' => $anl->orggrupp,
        );
    }
    return array('jobb' => array($ut));
}

function vakab_rest_resultat(WP_REST_Request $req) {
    global $wpdb;
    $anl = $req->get_param('_vakab_anlaggning');
    $jt = vakab_tabell('jobb');
    $pt = vakab_tabell('personer');
    $id = (int) $req->get_param('id');
    $j = $wpdb->get_row($wpdb->prepare("SELECT * FROM $jt WHERE id = %d AND anlaggning_id = %d", $id, $anl->id));
    if (!$j) { return new WP_Error('vakab_jobb', 'Okänt jobb.', array('status' => 404)); }

    $ok = (bool) $req->get_param('ok');
    $fel = sanitize_textarea_field((string) $req->get_param('fel'));
    $info = sanitize_textarea_field((string) $req->get_param('info'));
    $nu = vakab_nu();

    if ($ok) {
        $wpdb->update($jt, array('status' => 'klar', 'fel' => null, 'info' => $info, 'klar' => $nu), array('id' => $j->id));
        $p = vakab_hamta_person_id($j->person_id);
        if ($p) {
            // uppdatera bara personens status om inget nyare jobb väntar
            $nyare = (int) $wpdb->get_var($wpdb->prepare(
                "SELECT COUNT(*) FROM $jt WHERE person_id = %d AND id > %d AND status IN ('vantar','pagar')", $p->id, $j->id
            ));
            if (!$nyare) {
                if ($j->typ === 'spara') {
                    $wpdb->update($pt, array('status' => 'aktiv', 'andrad' => $nu), array('id' => $p->id));
                } elseif ($j->typ === 'ta_bort' && $j->vaka_namn === $p->vaka_namn) {
                    $wpdb->update($pt, array('status' => 'borttagen', 'andrad' => $nu), array('id' => $p->id));
                }
            }
        }
        do_action('vakab_jobb_klart', $j, true, '');
        return array('ok' => true);
    }

    $permanent = (bool) $req->get_param('permanent');
    if ($permanent || (int) $j->forsok >= VAKAB_MAX_FORSOK) {
        $wpdb->update($jt, array('status' => 'fel', 'fel' => $fel, 'info' => $info, 'klar' => $nu), array('id' => $j->id));
        $wpdb->update($pt, array('status' => 'fel', 'andrad' => $nu), array('id' => $j->person_id));
        do_action('vakab_jobb_klart', $j, false, $fel);
    } else {
        $wpdb->update($jt, array('status' => 'vantar', 'fel' => $fel, 'info' => $info), array('id' => $j->id));
    }
    return array('ok' => true);
}

/* ---------------------------------------------------------------- andra system */

function vakab_rest_svar($r) {
    if (is_wp_error($r)) { $r->add_data(array('status' => 400)); return $r; }
    return $r;
}

function vakab_rest_kunder(WP_REST_Request $req) {
    global $wpdb;
    $rader = $wpdb->get_results($wpdb->prepare(
        'SELECT ref, forrad, namn, vaka_namn, tagg, status, andrad FROM ' . vakab_tabell('personer') . ' WHERE anlaggning_id = %d ORDER BY id DESC',
        (int) $req->get_param('anlaggning')
    ));
    return $rader;
}

function vakab_rest_kund_status(WP_REST_Request $req) {
    $s = vakab_kund_status((int) $req->get_param('anlaggning'), (string) $req->get_param('ref'));
    return $s ?: new WP_Error('vakab_ref', 'Kunden finns inte.', array('status' => 404));
}

function vakab_rest_kund_spara(WP_REST_Request $req) {
    return vakab_rest_svar(vakab_spara_kund(
        (int) $req->get_param('anlaggning'), (string) $req->get_param('ref'),
        (string) $req->get_param('forrad'), (string) $req->get_param('namn'),
        $req->get_param('pin'), $req->get_param('tagg')
    ));
}

function vakab_rest_kund_tagg(WP_REST_Request $req) {
    return vakab_rest_svar(vakab_satt_tagg((int) $req->get_param('anlaggning'), (string) $req->get_param('ref'), (string) $req->get_param('tagg')));
}

function vakab_rest_kund_ta_bort(WP_REST_Request $req) {
    return vakab_rest_svar(vakab_ta_bort_kund((int) $req->get_param('anlaggning'), (string) $req->get_param('ref')));
}
