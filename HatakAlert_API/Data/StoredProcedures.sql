-- ==========================================
-- 1. USER ACCOUNT MANAGEMENT PROCEDURES
-- ==========================================

-- Create User Account & Hash Password (SHA2_256)
CREATE OR ALTER PROCEDURE dbo.sp_CreateUserAccount
    @Username VARCHAR(50),
    @Password VARCHAR(100),
    @UserRoleId INT,
    @OfficerBadgeNumber VARCHAR(50) = NULL,
    @ImpoundFacilityId VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Validate role existence
    IF NOT EXISTS (SELECT 1 FROM dbo.USER_ROLE WHERE UserRoleId = @UserRoleId)
    BEGIN
        RAISERROR('Invalid UserRoleId.', 16, 1);
        RETURN;
    END

    -- Validate facility if provided
    IF @ImpoundFacilityId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.IMPOUND_FACILITY WHERE ImpoundFacilityId = @ImpoundFacilityId)
    BEGIN
        RAISERROR('Invalid ImpoundFacilityId.', 16, 1);
        RETURN;
    END

    -- Validate officer badge if provided
    IF @OfficerBadgeNumber IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.OFFICER WHERE OfficerBadgeNumber = @OfficerBadgeNumber)
    BEGIN
        RAISERROR('Invalid OfficerBadgeNumber.', 16, 1);
        RETURN;
    END

    -- Validate unique username
    IF EXISTS (SELECT 1 FROM dbo.USER_ACCOUNT WHERE Username = @Username)
    BEGIN
        RAISERROR('Username already exists.', 16, 1);
        RETURN;
    END

    -- Auto-generate UserAccountId (e.g. USR-004)
    DECLARE @NextNum INT;
    DECLARE @NewId VARCHAR(50);
    
    SELECT @NextNum = ISNULL(MAX(CAST(SUBSTRING(UserAccountId, 5, LEN(UserAccountId) - 4) AS INT)), 0) + 1 
    FROM dbo.USER_ACCOUNT;
    
    SET @NewId = 'USR-' + RIGHT('000' + CAST(@NextNum AS VARCHAR), 3);

    -- Hash password using SHA2_256 and convert to hex string
    DECLARE @PasswordHash VARCHAR(255);
    SET @PasswordHash = LOWER(CONVERT(VARCHAR(64), HASHBYTES('SHA2_256', @Password), 2));

    INSERT INTO dbo.USER_ACCOUNT (
        UserAccountId, 
        Username, 
        PasswordHash, 
        UserRoleId, 
        OfficerBadgeNumber, 
        ImpoundFacilityId, 
        CreatedAt
    )
    VALUES (
        @NewId, 
        @Username, 
        @PasswordHash, 
        @UserRoleId, 
        @OfficerBadgeNumber, 
        @ImpoundFacilityId, 
        GETDATE()
    );

    -- Return the newly created user account info (excluding password hash)
    SELECT UserAccountId, Username, UserRoleId, OfficerBadgeNumber, ImpoundFacilityId, CreatedAt
    FROM dbo.USER_ACCOUNT
    WHERE UserAccountId = @NewId;
END;
GO

-- Verify User Login
CREATE OR ALTER PROCEDURE dbo.sp_VerifyUserLogin
    @Username VARCHAR(50),
    @Password VARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @PasswordHash VARCHAR(255);
    SET @PasswordHash = LOWER(CONVERT(VARCHAR(64), HASHBYTES('SHA2_256', @Password), 2));

    SELECT UserAccountId, Username, UserRoleId, OfficerBadgeNumber, ImpoundFacilityId, CreatedAt
    FROM dbo.USER_ACCOUNT
    WHERE Username = @Username AND PasswordHash = @PasswordHash;
END;
GO

-- Reset Password (Recovery)
CREATE OR ALTER PROCEDURE dbo.sp_ResetUserPassword
    @Username VARCHAR(50),
    @NewPassword VARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.USER_ACCOUNT WHERE Username = @Username)
    BEGIN
        RAISERROR('User account not found.', 16, 1);
        RETURN;
    END

    DECLARE @PasswordHash VARCHAR(255);
    SET @PasswordHash = LOWER(CONVERT(VARCHAR(64), HASHBYTES('SHA2_256', @NewPassword), 2));

    UPDATE dbo.USER_ACCOUNT
    SET PasswordHash = @PasswordHash
    WHERE Username = @Username;

    SELECT UserAccountId, Username, UserRoleId, OfficerBadgeNumber, ImpoundFacilityId, CreatedAt
    FROM dbo.USER_ACCOUNT
    WHERE Username = @Username;
END;
GO

-- Delete User Account
CREATE OR ALTER PROCEDURE dbo.sp_DeleteUserAccount
    @Username VARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    IF NOT EXISTS (SELECT 1 FROM dbo.USER_ACCOUNT WHERE Username = @Username)
    BEGIN
        RAISERROR('User account not found.', 16, 1);
        RETURN;
    END

    DELETE FROM dbo.USER_ACCOUNT
    WHERE Username = @Username;
    
    SELECT 1 AS Success;
END;
GO

-- Get User Account By ID
CREATE OR ALTER PROCEDURE dbo.sp_GetUserById
    @UserAccountId VARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT UserAccountId, Username, UserRoleId, OfficerBadgeNumber, ImpoundFacilityId, CreatedAt
    FROM dbo.USER_ACCOUNT
    WHERE UserAccountId = @UserAccountId;
END;
GO

-- Get User Account By Username
CREATE OR ALTER PROCEDURE dbo.sp_GetUserByUsername
    @Username VARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT UserAccountId, Username, UserRoleId, OfficerBadgeNumber, ImpoundFacilityId, CreatedAt
    FROM dbo.USER_ACCOUNT
    WHERE Username = @Username;
END;
GO


-- ==========================================
-- 2. MODIFIED TRANSACTION & METRIC PROCEDURES FOR ISOLATION
-- ==========================================

-- Alter sp_GetAllTowRecords to filter by facility
CREATE OR ALTER PROCEDURE dbo.sp_GetAllTowRecords
    @ImpoundFacilityId VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    
    SELECT * 
    FROM dbo.vw_ActiveTowDetails 
    WHERE (@ImpoundFacilityId IS NULL OR ImpoundFacilityId = @ImpoundFacilityId)
    ORDER BY TowedAt DESC;
END;
GO

-- Alter sp_GetTowRecordById to filter by facility
CREATE OR ALTER PROCEDURE dbo.sp_GetTowRecordById
    @TowRecordId VARCHAR(50),
    @ImpoundFacilityId VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT * 
    FROM dbo.vw_ActiveTowDetails
    WHERE TowRecordId = @TowRecordId
      AND (@ImpoundFacilityId IS NULL OR ImpoundFacilityId = @ImpoundFacilityId);
END;
GO

-- Alter sp_SearchTowRecordByPlate to filter by facility
CREATE OR ALTER PROCEDURE dbo.sp_SearchTowRecordByPlate
    @PlateNumber VARCHAR(50),
    @ImpoundFacilityId VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    
    SELECT * 
    FROM dbo.vw_ActiveTowDetails 
    WHERE PlateNumber LIKE '%' + @PlateNumber + '%'
      AND (@ImpoundFacilityId IS NULL OR ImpoundFacilityId = @ImpoundFacilityId);
END;
GO

-- Alter sp_GetDashboardStats to filter by facility
CREATE OR ALTER PROCEDURE dbo.sp_GetDashboardStats
    @ImpoundFacilityId VARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        (SELECT COUNT(*) FROM dbo.vw_ActiveTowDetails WHERE TowStatusCode IN ('TOWED', 'IN_TRANSIT') AND (@ImpoundFacilityId IS NULL OR ImpoundFacilityId = @ImpoundFacilityId)) AS ActiveTows,
        (SELECT COUNT(*) FROM dbo.vw_ActiveTowDetails WHERE TowStatusCode = 'IMPOUNDED' AND (@ImpoundFacilityId IS NULL OR ImpoundFacilityId = @ImpoundFacilityId)) AS ImpoundedCount,
        (SELECT COUNT(*) FROM dbo.vw_ActiveTowDetails WHERE TowStatusCode = 'READY_FOR_RELEASE' AND (@ImpoundFacilityId IS NULL OR ImpoundFacilityId = @ImpoundFacilityId)) AS ReadyForReleaseCount,
        (SELECT ISNULL(SUM(AmountPaid), 0) FROM dbo.vw_ActiveTowDetails WHERE (@ImpoundFacilityId IS NULL OR ImpoundFacilityId = @ImpoundFacilityId)) AS RevenueCollected;
END;
GO
