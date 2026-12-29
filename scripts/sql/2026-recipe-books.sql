BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222182626_RecipeBooks'
)
BEGIN
    CREATE TABLE [RecipeBooks] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [Description] nvarchar(1000) NULL,
        [CoverColor] nvarchar(7) NOT NULL,
        [UseLiveTagRules] bit NOT NULL,
        [RequireAllTags] bit NOT NULL,
        CONSTRAINT [PK_RecipeBooks] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222182626_RecipeBooks'
)
BEGIN
    CREATE TABLE [RecipeBookRecipes] (
        [Id] int NOT NULL IDENTITY,
        [RecipeBookId] int NOT NULL,
        [RecipeId] int NOT NULL,
        [IsExcluded] bit NOT NULL,
        CONSTRAINT [PK_RecipeBookRecipes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RecipeBookRecipes_RecipeBooks_RecipeBookId] FOREIGN KEY ([RecipeBookId]) REFERENCES [RecipeBooks] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_RecipeBookRecipes_Recipes_RecipeId] FOREIGN KEY ([RecipeId]) REFERENCES [Recipes] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222182626_RecipeBooks'
)
BEGIN
    CREATE TABLE [RecipeBookTags] (
        [Id] int NOT NULL IDENTITY,
        [RecipeBookId] int NOT NULL,
        [Tag] nvarchar(100) NOT NULL,
        CONSTRAINT [PK_RecipeBookTags] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RecipeBookTags_RecipeBooks_RecipeBookId] FOREIGN KEY ([RecipeBookId]) REFERENCES [RecipeBooks] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222182626_RecipeBooks'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RecipeBookRecipes_RecipeBookId_RecipeId] ON [RecipeBookRecipes] ([RecipeBookId], [RecipeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222182626_RecipeBooks'
)
BEGIN
    CREATE INDEX [IX_RecipeBookRecipes_RecipeId] ON [RecipeBookRecipes] ([RecipeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222182626_RecipeBooks'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RecipeBookTags_RecipeBookId_Tag] ON [RecipeBookTags] ([RecipeBookId], [Tag]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261222182626_RecipeBooks'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261222182626_RecipeBooks', N'9.0.18');
END;

COMMIT;
GO

