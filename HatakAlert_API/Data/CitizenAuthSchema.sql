IF OBJECT_ID('dbo.CITIZEN_ACCOUNT', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CITIZEN_ACCOUNT
    (
        CitizenAccountId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
        Email NVARCHAR(256) NOT NULL,
        NormalizedEmail NVARCHAR(256) NOT NULL UNIQUE,
        PasswordHash NVARCHAR(512) NOT NULL,
        FullName NVARCHAR(200) NOT NULL,
        PlateNumber VARCHAR(20) NOT NULL,
        NationalIdHash CHAR(64) NOT NULL,
        EVerifyReference NVARCHAR(100) NULL,
        IdentityVerifiedAtUtc DATETIME2 NOT NULL,
        CreatedAtUtc DATETIME2 NOT NULL
    );
    CREATE INDEX IX_CITIZEN_ACCOUNT_PlateNumber ON dbo.CITIZEN_ACCOUNT(PlateNumber);
END;
