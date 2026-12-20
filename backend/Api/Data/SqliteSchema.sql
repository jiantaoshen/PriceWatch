CREATE TABLE tracked_items (
  id TEXT NOT NULL,
  item_type TEXT NOT NULL,
  name TEXT NOT NULL,
  currency TEXT NOT NULL,
  unit TEXT,
  target_price TEXT,
  comparison_quantity TEXT NOT NULL,
  target_unit_price TEXT,
  current_price TEXT,
  current_quantity TEXT,
  current_unit_price TEXT,
  previous_price TEXT,
  previous_quantity TEXT,
  previous_unit_price TEXT,
  check_interval_minutes INTEGER,
  tracking_enabled INTEGER NOT NULL,
  last_checked_at TEXT,
  last_successful_price_at TEXT,
  last_price_changed_at TEXT,
  archived_at TEXT,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE item_sources (
  id INTEGER NOT NULL,
  item_id TEXT NOT NULL,
  store TEXT NOT NULL,
  url TEXT,
  scraping_enabled INTEGER NOT NULL,
  default_quantity TEXT NOT NULL,
  note TEXT,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL,
  archived_at TEXT,
  PRIMARY KEY (id),
  UNIQUE (item_id, id),
  FOREIGN KEY (item_id) REFERENCES tracked_items (id)
);

CREATE TABLE scrape_runs (
  id TEXT NOT NULL,
  started_at TEXT NOT NULL,
  finished_at TEXT,
  status TEXT NOT NULL,
  total_items INTEGER NOT NULL,
  successful INTEGER NOT NULL,
  failed INTEGER NOT NULL,
  suspicious INTEGER NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE scrape_results (
  id INTEGER NOT NULL,
  run_id TEXT NOT NULL,
  item_id TEXT NOT NULL,
  source_id INTEGER NOT NULL,
  scraped_price TEXT,
  scraped_quantity TEXT,
  scraped_unit_price TEXT,
  result_status TEXT NOT NULL,
  error TEXT,
  suspicious_reason TEXT,
  review_status TEXT NOT NULL,
  review_note TEXT,
  reviewed_at TEXT,
  created_at TEXT NOT NULL,
  observed_at TEXT NOT NULL,
  PRIMARY KEY (id),
  UNIQUE (run_id, source_id),
  FOREIGN KEY (run_id) REFERENCES scrape_runs (id),
  FOREIGN KEY (item_id) REFERENCES tracked_items (id),
  FOREIGN KEY (item_id, source_id) REFERENCES item_sources (item_id, id)
);

CREATE TABLE price_history (
  id INTEGER NOT NULL,
  item_id TEXT NOT NULL,
  source_id INTEGER NOT NULL,
  scrape_result_id INTEGER,
  price TEXT NOT NULL,
  quantity TEXT NOT NULL,
  unit_price TEXT NOT NULL,
  origin TEXT NOT NULL,
  recorded_at TEXT NOT NULL,
  PRIMARY KEY (id),
  UNIQUE (scrape_result_id),
  FOREIGN KEY (item_id) REFERENCES tracked_items (id),
  FOREIGN KEY (item_id, source_id) REFERENCES item_sources (item_id, id),
  FOREIGN KEY (scrape_result_id) REFERENCES scrape_results (id)
);

CREATE TABLE best_price_states (
  id INTEGER NOT NULL,
  item_id TEXT NOT NULL,
  unit_price TEXT NOT NULL,
  cause TEXT NOT NULL,
  recorded_at TEXT NOT NULL,
  PRIMARY KEY (id),
  UNIQUE (item_id, id),
  FOREIGN KEY (item_id) REFERENCES tracked_items (id)
);

CREATE TABLE best_price_state_sources (
  best_price_state_id INTEGER NOT NULL,
  source_id INTEGER NOT NULL,
  item_id TEXT NOT NULL,
  PRIMARY KEY (best_price_state_id, source_id),
  FOREIGN KEY (item_id, best_price_state_id) REFERENCES best_price_states (item_id, id),
  FOREIGN KEY (item_id, source_id) REFERENCES item_sources (item_id, id)
);

CREATE TABLE price_alert_events (
  id INTEGER NOT NULL,
  item_id TEXT NOT NULL,
  unit_price TEXT NOT NULL,
  target_unit_price TEXT NOT NULL,
  status TEXT NOT NULL,
  created_at TEXT NOT NULL,
  sent_at TEXT,
  error TEXT,
  best_price_state_id INTEGER NOT NULL,
  PRIMARY KEY (id),
  UNIQUE (best_price_state_id),
  FOREIGN KEY (item_id) REFERENCES tracked_items (id),
  FOREIGN KEY (item_id, best_price_state_id) REFERENCES best_price_states (item_id, id)
);

CREATE INDEX idx_tracked_items_item_type ON tracked_items (item_type);

CREATE INDEX idx_tracked_items_archived_at ON tracked_items (archived_at);

CREATE INDEX idx_item_sources_item_id_archived_at ON item_sources (item_id, archived_at);

CREATE INDEX idx_scrape_runs_started_at ON scrape_runs (started_at);

CREATE INDEX idx_scrape_results_run_id ON scrape_results (run_id);

CREATE INDEX idx_scrape_results_item_id_review_status ON scrape_results (item_id, review_status);

CREATE INDEX idx_price_history_item_id_recorded_at ON price_history (item_id, recorded_at);

CREATE INDEX idx_price_history_source_id_recorded_at ON price_history (source_id, recorded_at);

CREATE INDEX idx_best_price_states_item_id_recorded_at ON best_price_states (item_id, recorded_at);

CREATE INDEX idx_best_price_state_sources_item_id_source_id ON best_price_state_sources (item_id, source_id);
