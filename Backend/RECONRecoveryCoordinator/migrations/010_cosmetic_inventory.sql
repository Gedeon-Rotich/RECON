CREATE TABLE IF NOT EXISTS recon_cosmetic_catalog(
 item_id text PRIMARY KEY CHECK(item_id ~ '^[a-z0-9_]{3,64}$'),
 slot text NOT NULL CHECK(slot IN('operator_skin','weapon_skin','parachute','banner','emblem')),
 display_name text NOT NULL,description text NOT NULL,
 rarity text NOT NULL CHECK(rarity IN('common','rare','epic','legendary')),
 required_level integer NOT NULL CHECK(required_level BETWEEN 1 AND 100),asset_key text NOT NULL,enabled boolean NOT NULL DEFAULT true
);
CREATE TABLE IF NOT EXISTS recon_player_cosmetics(
 player_id text NOT NULL CHECK(length(player_id) BETWEEN 1 AND 64),
 item_id text NOT NULL REFERENCES recon_cosmetic_catalog(item_id),
 grant_source text NOT NULL CHECK(grant_source IN('account-level','achievement','seasonal','admin-grant')),
 granted_at_utc timestamptz NOT NULL,PRIMARY KEY(player_id,item_id)
);
CREATE INDEX IF NOT EXISTS ix_recon_player_cosmetics_player ON recon_player_cosmetics(player_id,granted_at_utc DESC);
CREATE TABLE IF NOT EXISTS recon_player_equipped_cosmetics(
 player_id text NOT NULL CHECK(length(player_id) BETWEEN 1 AND 64),
 slot text NOT NULL CHECK(slot IN('operator_skin','weapon_skin','parachute','banner','emblem')),
 item_id text NOT NULL,equipped_at_utc timestamptz NOT NULL,PRIMARY KEY(player_id,slot),
 FOREIGN KEY(player_id,item_id) REFERENCES recon_player_cosmetics(player_id,item_id) ON DELETE CASCADE
);
INSERT INTO recon_cosmetic_catalog(item_id,slot,display_name,description,rarity,required_level,asset_key,enabled) VALUES
 ('operator_field_standard','operator_skin','Field Standard','Standard RECON field operator appearance.','common',1,'operator/field_standard',true),
 ('banner_recruit','banner','Recruit Banner','A clean starter profile banner.','common',1,'banner/recruit',true),
 ('emblem_first_contact','emblem','First Contact','Starter RECON insignia for your profile.','common',1,'emblem/first_contact',true),
 ('weapon_carbon','weapon_skin','Carbon Finish','Dark carbon finish for a supported rifle.','rare',3,'weapon/carbon',true),
 ('parachute_recon_wings','parachute','RECON Wings','A RECON-branded parachute appearance.','rare',5,'parachute/recon_wings',true),
 ('operator_urban_sentinel','operator_skin','Urban Sentinel','Urban operator uniform appearance.','epic',10,'operator/urban_sentinel',true),
 ('weapon_arctic','weapon_skin','Arctic Pattern','Cold-weather rifle appearance.','epic',15,'weapon/arctic',true),
 ('banner_veteran','banner','Veteran Banner','A profile banner for experienced operators.','epic',20,'banner/veteran',true),
 ('parachute_solar_trail','parachute','Solar Descent','A bright parachute trail appearance.','legendary',30,'parachute/solar_descent',true)
ON CONFLICT(item_id) DO NOTHING;
