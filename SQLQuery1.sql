BEGIN TRANSACTION;

UPDATE CrimeReports
SET
    AssignedPoliceOfficerId = 1,
    Status = 'Assigned to Officer'
WHERE Id = 4
  AND AssignedPoliceOfficerId IS NULL;

IF @@ROWCOUNT = 1
BEGIN
    COMMIT TRANSACTION;
    PRINT 'Complaint CR-00004 assigned successfully.';
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    PRINT 'Assignment failed. Please verify the complaint.';
END