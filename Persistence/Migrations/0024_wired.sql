ALTER TABLE `definition_furniture`
  MODIFY COLUMN `interaction_logic` enum('none','toggle','teleport','vending','gate','roller','petfood','petnest','petwater','pettoy','pettreat','totem_leg','totem_head','totem_planet','hockey_light','sound_disk','football','football_goal','football_countdown','football_score_counter','clothing_gate','toggle_multiheight','pool_inflatable','pressure_plate','banzai_tile','banzai_gate','banzai_score','banzai_countdown','banzai_puck','banzai_teleport','banzai_apparatus','banzai_pyramid','firework','icetag_tag_pole','icetag_skating_patch','lever_switch','freeze_tile','freeze_block','freeze_gate','freeze_counter','freeze_exit','freeze_score','wired_trigger','wired_condition','wired_effect','wired_addon') COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT 'none';

UPDATE `definition_furniture` f
JOIN (
  SELECT 'wf_trg_says_something' AS classname, 'wired_trigger' AS logic, 0 AS code UNION ALL
  SELECT 'wf_trg_walks_on_furni', 'wired_trigger', 1 UNION ALL
  SELECT 'wf_trg_walks_off_furni', 'wired_trigger', 2 UNION ALL
  SELECT 'wf_trg_at_given_time', 'wired_trigger', 3 UNION ALL
  SELECT 'wf_trg_state_changed', 'wired_trigger', 4 UNION ALL
  SELECT 'wf_trg_periodically', 'wired_trigger', 6 UNION ALL
  SELECT 'wf_trg_enter_room', 'wired_trigger', 7 UNION ALL
  SELECT 'wf_trg_game_starts', 'wired_trigger', 8 UNION ALL
  SELECT 'wf_trg_game_ends', 'wired_trigger', 9 UNION ALL
  SELECT 'wf_trg_score_achieved', 'wired_trigger', 10 UNION ALL
  SELECT 'wf_cnd_match_snapshot', 'wired_condition', 0 UNION ALL
  SELECT 'wf_cnd_furnis_hv_avtrs', 'wired_condition', 1 UNION ALL
  SELECT 'wf_cnd_trggrer_on_frn', 'wired_condition', 2 UNION ALL
  SELECT 'wf_cnd_time_more_than', 'wired_condition', 3 UNION ALL
  SELECT 'wf_cnd_time_less_than', 'wired_condition', 4 UNION ALL
  SELECT 'wf_act_toggle_state', 'wired_effect', 0 UNION ALL
  SELECT 'wf_act_reset_timers', 'wired_effect', 1 UNION ALL
  SELECT 'wf_act_match_to_sshot', 'wired_effect', 3 UNION ALL
  SELECT 'wf_act_move_rotate', 'wired_effect', 4 UNION ALL
  SELECT 'wf_act_give_score', 'wired_effect', 6 UNION ALL
  SELECT 'wf_act_show_message', 'wired_effect', 7 UNION ALL
  SELECT 'wf_act_teleport_to', 'wired_effect', 8 UNION ALL
  SELECT 'wf_xtra_random', 'wired_addon', 0 UNION ALL
  SELECT 'wf_xtra_unseen', 'wired_addon', 1
) t ON t.classname = f.classname
SET f.`interaction_logic` = t.logic, f.`interaction_ids` = JSON_ARRAY(t.code);

UPDATE `definition_furniture` SET `logic_class` = 'randomstate' WHERE `classname` = 'wf_colorwheel' AND `logic_class` = 'multistate';

CREATE TABLE IF NOT EXISTS `users_items_wired` (
  `item_ref` int unsigned NOT NULL,
  `string_param` varchar(255) COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT '',
  `int_params` json DEFAULT NULL,
  `stuff_ids` json DEFAULT NULL,
  `delay` int NOT NULL DEFAULT '0',
  `snapshot` json DEFAULT NULL,
  PRIMARY KEY (`item_ref`),
  CONSTRAINT `fk_users_items_wired_item` FOREIGN KEY (`item_ref`) REFERENCES `users_items` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
