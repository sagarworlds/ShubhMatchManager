namespace ShubhMatchManager.Models;

public enum Gender { Male = 0, Female = 1 }

public enum MaritalStatus
{
    NeverMarried = 0,
    Divorced = 1,
    Widowed = 2,
    Separated = 3
}

public enum MatchStatus
{
    Suggested = 0,
    FamilyContacted = 1,
    MeetingDone = 2,
    Accepted = 3,
    Rejected = 4,
    Married = 5
}

public enum PaymentSide { Groom = 0, Bride = 1 }

public enum PaymentMode { Cash = 0, UPI = 1, Bank = 2, Cheque = 3 }

public enum DocumentType { Aadhaar = 0, Horoscope = 1, Photo = 2, Certificate = 3, Other = 4 }

public enum MeetingStatus { Scheduled = 0, Completed = 1, Cancelled = 2 }

public enum ThemePreference { System = 0, Light = 1, Dark = 2 }

public enum VarianceType { None = 0, Concession = 1, Surcharge = 2 }
