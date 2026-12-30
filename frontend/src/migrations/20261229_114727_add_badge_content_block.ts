import { MigrateUpArgs, MigrateDownArgs, sql } from '@payloadcms/db-postgres'

export async function up({ db }: MigrateUpArgs): Promise<void> {
  await db.execute(sql`
   CREATE TYPE "public"."enum_pages_blocks_badge_colour" AS ENUM('blue', 'purple', 'bright-purple', 'red', 'green', 'black', 'grey');
  CREATE TYPE "public"."enum__pages_v_blocks_badge_colour" AS ENUM('blue', 'purple', 'bright-purple', 'red', 'green', 'black', 'grey');
  CREATE TABLE "pages_blocks_badge" (
  	"_order" integer NOT NULL,
  	"_parent_id" integer NOT NULL,
  	"_path" text NOT NULL,
  	"id" varchar PRIMARY KEY NOT NULL,
  	"text" varchar,
  	"colour" "enum_pages_blocks_badge_colour" DEFAULT 'blue',
  	"large" boolean DEFAULT false,
  	"block_name" varchar
  );
  
  CREATE TABLE "_pages_v_blocks_badge" (
  	"_order" integer NOT NULL,
  	"_parent_id" integer NOT NULL,
  	"_path" text NOT NULL,
  	"id" serial PRIMARY KEY NOT NULL,
  	"text" varchar,
  	"colour" "enum__pages_v_blocks_badge_colour" DEFAULT 'blue',
  	"large" boolean DEFAULT false,
  	"_uuid" varchar,
  	"block_name" varchar
  );
  
  ALTER TABLE "pages_blocks_badge" ADD CONSTRAINT "pages_blocks_badge_parent_id_fk" FOREIGN KEY ("_parent_id") REFERENCES "public"."pages"("id") ON DELETE cascade ON UPDATE no action;
  ALTER TABLE "_pages_v_blocks_badge" ADD CONSTRAINT "_pages_v_blocks_badge_parent_id_fk" FOREIGN KEY ("_parent_id") REFERENCES "public"."_pages_v"("id") ON DELETE cascade ON UPDATE no action;
  CREATE INDEX "pages_blocks_badge_order_idx" ON "pages_blocks_badge" USING btree ("_order");
  CREATE INDEX "pages_blocks_badge_parent_id_idx" ON "pages_blocks_badge" USING btree ("_parent_id");
  CREATE INDEX "pages_blocks_badge_path_idx" ON "pages_blocks_badge" USING btree ("_path");
  CREATE INDEX "_pages_v_blocks_badge_order_idx" ON "_pages_v_blocks_badge" USING btree ("_order");
  CREATE INDEX "_pages_v_blocks_badge_parent_id_idx" ON "_pages_v_blocks_badge" USING btree ("_parent_id");
  CREATE INDEX "_pages_v_blocks_badge_path_idx" ON "_pages_v_blocks_badge" USING btree ("_path");`)
}

export async function down({ db }: MigrateDownArgs): Promise<void> {
  await db.execute(sql`
   DROP TABLE "pages_blocks_badge" CASCADE;
  DROP TABLE "_pages_v_blocks_badge" CASCADE;
  DROP TYPE "public"."enum_pages_blocks_badge_colour";
  DROP TYPE "public"."enum__pages_v_blocks_badge_colour";`)
}
