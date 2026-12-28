CREATE INDEX IF NOT EXISTS ix_recon_leaderboard_match_squad
  ON recon_match_participant_results(match_id, environment_id, squad_id, placement);
