namespace YMo_BE.Enums;

public enum DriverStatus { Draft = 0, Pending = 1, RequiresUpdate = 2, Active = 3, Rejected = 4, Suspended = 5 }
public enum Gender { Unspecified = 0, Male = 1, Female = 2, Other = 3 }
public enum VehicleType { Motorcycle = 1, Car = 2 }
public enum VehicleStatus { Draft = 0, Pending = 1, Approved = 2, RequiresUpdate = 3, Rejected = 4, Suspended = 5 }
public enum DocumentStatus { Pending = 0, Approved = 1, Rejected = 2, RequiresUpdate = 3 }
public enum SessionStatus { Active = 1, Completed = 2, Terminated = 3, Closing = 4 }
public enum DriverDocumentKind { IdentityCard = 1, VehicleRegistration = 2, DrivingLicense = 3, VehicleInspection = 4 }
public enum VehicleImageType { Front = 1, Rear = 2, Left = 3, Right = 4, Interior = 5 }
