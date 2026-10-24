-- 外国語学習スタジオのデータベース（LangStudioDb）
-- 何度流しても安全なように「無ければ作る」書き方にしている。
-- 辞書のキー列（lemma_key / form_key / word_key）は大文字小文字・かなの区別を確実にするため BIN2 照合で持つ
-- （サーバーの既定 Japanese_CI_AS のままだと、かな・全半角を同じ扱いにしてしまう）。
-- アプリ（SchemaInstaller）は GO で区切って 1 塊ずつ流す。

IF DB_ID(N'LangStudioDb') IS NULL
    CREATE DATABASE LangStudioDb;
GO

USE LangStudioDb;
GO

-- 取得元（ライセンスの表示に使う）
IF OBJECT_ID(N'dbo.t_source', N'U') IS NULL
CREATE TABLE dbo.t_source (
    source_code   VARCHAR(30)    NOT NULL PRIMARY KEY,
    name_ja       NVARCHAR(100)  NOT NULL,
    base_url      NVARCHAR(400)  NOT NULL,
    license       NVARCHAR(100)  NOT NULL,
    license_url   NVARCHAR(400)  NOT NULL,
    usage_ja      NVARCHAR(400)  NOT NULL
);
GO

-- 語彙（1 言語・1 見出し語で 1 行。品詞ごとの意味は t_sense に持つ）
IF OBJECT_ID(N'dbo.t_lexeme', N'U') IS NULL
CREATE TABLE dbo.t_lexeme (
    lexeme_id        INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    lang             CHAR(2)        NOT NULL,
    lemma            NVARCHAR(200)  NOT NULL,
    lemma_key        NVARCHAR(200)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    pos_ja           NVARCHAR(100)  NOT NULL DEFAULT N'',
    reading          NVARCHAR(300)  NULL,
    traditional      NVARCHAR(200)  COLLATE Latin1_General_100_BIN2 NULL,
    gloss_ja         NVARCHAR(1000) NULL,
    gloss_en         NVARCHAR(2000) NULL,
    etymology_ja     NVARCHAR(MAX)  NULL,
    etymology_en     NVARCHAR(MAX)  NULL,
    etymology_chain  NVARCHAR(2000) NULL,
    glyph_origin     NVARCHAR(1000) NULL,
    origin_notes     NVARCHAR(MAX)  NULL,
    user_note        NVARCHAR(MAX)  NULL,
    aspect           VARCHAR(10)    NULL,
    aspect_partner   NVARCHAR(300)  NULL,
    gender           VARCHAR(10)    NULL,
    sources          VARCHAR(200)   NOT NULL DEFAULT '',
    is_user_edited   BIT            NOT NULL DEFAULT 0,
    created_at       DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME(),
    updated_at       DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME(),
    CONSTRAINT uq_lexeme UNIQUE (lang, lemma_key)
);
GO

-- 語義（どの取得元の、どの品詞の意味か）
IF OBJECT_ID(N'dbo.t_sense', N'U') IS NULL
CREATE TABLE dbo.t_sense (
    sense_id     INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    lexeme_id    INT            NOT NULL REFERENCES dbo.t_lexeme(lexeme_id) ON DELETE CASCADE,
    seq          INT            NOT NULL,
    pos_ja       NVARCHAR(30)   NOT NULL DEFAULT N'',
    gloss_lang   CHAR(2)        NOT NULL,
    gloss        NVARCHAR(1000) NOT NULL,
    reading      NVARCHAR(100)  NULL,
    example      NVARCHAR(1000) NULL,
    example_tr   NVARCHAR(1000) NULL,
    source_code  VARCHAR(30)    NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_sense_lexeme')
    CREATE INDEX ix_sense_lexeme ON dbo.t_sense(lexeme_id, source_code);
GO

-- 変化形 → 見出し語（ロシア語の格変化・英語の過去形など）
IF OBJECT_ID(N'dbo.t_form', N'U') IS NULL
CREATE TABLE dbo.t_form (
    form_id      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    lang         CHAR(2)        NOT NULL,
    form         NVARCHAR(200)  NOT NULL,
    form_key     NVARCHAR(200)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    lemma        NVARCHAR(200)  NOT NULL,
    lemma_key    NVARCHAR(200)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    pos_ja       NVARCHAR(30)   NOT NULL DEFAULT N'',
    tags         VARCHAR(200)   NOT NULL,
    source_code  VARCHAR(30)    NOT NULL,
    updated_at   DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME(),
    CONSTRAINT uq_form UNIQUE (lang, form_key, lemma_key, tags)
);
GO

-- 取り込んだ Web ページ（版番号で更新を検知する）
IF OBJECT_ID(N'dbo.t_page', N'U') IS NULL
CREATE TABLE dbo.t_page (
    site           VARCHAR(40)    NOT NULL,
    title          NVARCHAR(255)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    final_title    NVARCHAR(255)  NOT NULL,
    lang           CHAR(2)        NOT NULL,
    revid          BIGINT         NOT NULL DEFAULT 0,
    rev_timestamp  DATETIME2(0)   NULL,
    content_hash   CHAR(64)       NOT NULL DEFAULT '',
    status         VARCHAR(10)    NOT NULL,
    content        NVARCHAR(MAX)  NULL,
    fetched_at     DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME(),
    CONSTRAINT pk_page PRIMARY KEY (site, title)
);
GO

-- 頻度順の語の一覧（取り込む順番に使う）
IF OBJECT_ID(N'dbo.t_frequency', N'U') IS NULL
CREATE TABLE dbo.t_frequency (
    lang         CHAR(2)        NOT NULL,
    word_key     NVARCHAR(200)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    word         NVARCHAR(200)  NOT NULL,
    rank_no      INT            NOT NULL,
    occurrences  BIGINT         NOT NULL,
    CONSTRAINT pk_frequency PRIMARY KEY (lang, word_key)
);
GO

-- 文法辞書
IF OBJECT_ID(N'dbo.t_grammar', N'U') IS NULL
CREATE TABLE dbo.t_grammar (
    grammar_id          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    code                VARCHAR(40)    NOT NULL UNIQUE,
    lang                CHAR(2)        NOT NULL,
    name_ja             NVARCHAR(100)  NOT NULL,
    category_ja         NVARCHAR(50)   NOT NULL,
    level_ja            NVARCHAR(10)   NOT NULL,
    pattern             NVARCHAR(2000) NOT NULL,
    ja_markers          NVARCHAR(400)  NOT NULL DEFAULT N'',
    summary_ja          NVARCHAR(400)  NOT NULL,
    explanation_ja      NVARCHAR(MAX)  NOT NULL,
    origin_ja           NVARCHAR(MAX)  NOT NULL,
    translation_tip_ja  NVARCHAR(MAX)  NOT NULL,
    example             NVARCHAR(400)  NOT NULL,
    example_ja          NVARCHAR(400)  NOT NULL,
    is_builtin          BIT            NOT NULL DEFAULT 1,
    is_user_edited      BIT            NOT NULL DEFAULT 0,
    catalog_version     INT            NOT NULL DEFAULT 0,
    updated_at          DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME()
);
GO

-- 文法項目の Web 参照（原文の抜粋と版）
IF OBJECT_ID(N'dbo.t_grammar_ref', N'U') IS NULL
CREATE TABLE dbo.t_grammar_ref (
    ref_id        INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    grammar_code  VARCHAR(40)    NOT NULL,
    site          VARCHAR(40)    NOT NULL,
    title         NVARCHAR(255)  NOT NULL,
    section       NVARCHAR(200)  NOT NULL DEFAULT N'',
    url           NVARCHAR(600)  NOT NULL,
    excerpt       NVARCHAR(MAX)  NULL,
    revid         BIGINT         NOT NULL DEFAULT 0,
    content_hash  CHAR(64)       NOT NULL DEFAULT '',
    status        VARCHAR(10)    NOT NULL DEFAULT 'pending',
    fetched_at    DATETIME2(0)   NULL,
    CONSTRAINT uq_grammar_ref UNIQUE (grammar_code, site, title, section)
);
GO

-- 取得の記録
IF OBJECT_ID(N'dbo.t_fetch_log', N'U') IS NULL
CREATE TABLE dbo.t_fetch_log (
    log_id       INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    started_at   DATETIME2(0)   NOT NULL,
    finished_at  DATETIME2(0)   NULL,
    kind_ja      NVARCHAR(50)   NOT NULL,
    target       NVARCHAR(400)  NOT NULL,
    added        INT            NOT NULL DEFAULT 0,
    updated      INT            NOT NULL DEFAULT 0,
    unchanged    INT            NOT NULL DEFAULT 0,
    failed       INT            NOT NULL DEFAULT 0,
    result_ja    NVARCHAR(20)   NOT NULL DEFAULT N'実行中',
    message      NVARCHAR(MAX)  NULL
);
GO

-- 変更の履歴（Web 更新・手動編集）
IF OBJECT_ID(N'dbo.t_change', N'U') IS NULL
CREATE TABLE dbo.t_change (
    change_id    INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    changed_at   DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME(),
    entity_ja    NVARCHAR(30)   NOT NULL,
    entity_key   NVARCHAR(400)  NOT NULL,
    field        NVARCHAR(60)   NOT NULL,
    old_value    NVARCHAR(MAX)  NULL,
    new_value    NVARCHAR(MAX)  NULL,
    reason_ja    NVARCHAR(30)   NOT NULL,
    source_code  VARCHAR(30)    NOT NULL DEFAULT ''
);
GO

-- 読み込んだ対訳ファイルと、その解説
IF OBJECT_ID(N'dbo.t_study_file', N'U') IS NULL
CREATE TABLE dbo.t_study_file (
    file_id      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    path         NVARCHAR(500)  NOT NULL,
    file_name    NVARCHAR(260)  NOT NULL,
    file_hash    CHAR(64)       NOT NULL,
    format_ja    NVARCHAR(50)   NOT NULL,
    pair_count   INT            NOT NULL,
    imported_at  DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME()
);
GO

IF OBJECT_ID(N'dbo.t_study_pair', N'U') IS NULL
CREATE TABLE dbo.t_study_pair (
    pair_id        INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    file_id        INT            NOT NULL REFERENCES dbo.t_study_file(file_id) ON DELETE CASCADE,
    seq            INT            NOT NULL,
    line_no        INT            NOT NULL,
    lang           CHAR(2)        NOT NULL,
    source_text    NVARCHAR(2000) NOT NULL,
    japanese_text  NVARCHAR(2000) NOT NULL,
    explanation    NVARCHAR(MAX)  NULL,
    analyzed_at    DATETIME2(0)   NULL
);
GO

-- 設定（文法カタログの版など）
IF OBJECT_ID(N'dbo.t_setting', N'U') IS NULL
CREATE TABLE dbo.t_setting (
    setting_key    VARCHAR(60)    NOT NULL PRIMARY KEY,
    setting_value  NVARCHAR(MAX)  NOT NULL,
    updated_at     DATETIME2(0)   NOT NULL DEFAULT SYSDATETIME()
);
GO
