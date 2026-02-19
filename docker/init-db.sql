-- NexusAI PostgreSQL initialization script
-- Creates required extensions and initial schema

-- Enable pgvector extension for embeddings
CREATE EXTENSION IF NOT EXISTS vector;

-- Enable UUID generation
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- Create pg_stat_statements for query analysis
CREATE EXTENSION IF NOT EXISTS pg_stat_statements;

-- Grant permissions
GRANT ALL PRIVILEGES ON DATABASE nexusai TO nexusai;

-- Log successful initialization
DO $$ BEGIN
  RAISE NOTICE 'NexusAI database initialized with pgvector v% support', extversion
  FROM pg_extension WHERE extname = 'vector';
END $$;
