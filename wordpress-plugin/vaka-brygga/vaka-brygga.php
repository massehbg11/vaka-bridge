<?php
/**
 * Plugin Name: Vaka-brygga
 * Description: Lägger till, ändrar och tar bort personer (PIN-kod och tagg) i Axema Vaka via en brygga som körs på en dator vid varje anläggning. Fristående från bokningssystemet.
 * Version: 0.1.0
 * Requires at least: 5.8
 * Requires PHP: 7.4
 * Text Domain: vaka-brygga
 */

if (!defined('ABSPATH')) { exit; }

define('VAKAB_VERSION', '0.1.0');
define('VAKAB_DB_VERSION', '2');
define('VAKAB_CAP', 'manage_options');

require_once __DIR__ . '/includes/data.php';
require_once __DIR__ . '/includes/api.php';
require_once __DIR__ . '/includes/rest.php';
if (is_admin()) {
    require_once __DIR__ . '/includes/admin.php';
}

register_activation_hook(__FILE__, 'vakab_installera');
add_action('plugins_loaded', function () {
    if (get_option('vakab_db_version') !== VAKAB_DB_VERSION) { vakab_installera(); }
});
