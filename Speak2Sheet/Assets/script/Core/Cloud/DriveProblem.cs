using System;

namespace Speak2Sheet
{
    public enum DriveProblem
    {
        /// <summary>No internet, or Google is busy: works again later without the user.</summary>
        Offline,
        /// <summary>The permission of the user has ended.</summary>
        SignIn,
        /// <summary>The file was deleted or is no longer shared.</summary>
        Gone,
        /// <summary>Google refuses, usually because the user may only read the file.</summary>
        Refused,
        /// <summary>Not a spreadsheet that can be edited here.</summary>
        Unsupported,
        TooLarge,
        /// <summary>Somebody else wrote something different in the same cells.</summary>
        SameCells,
        /// <summary>The table on Google Drive was rearranged, so that the place of a grade is no longer certain.</summary>
        OtherLayout
    }

    public sealed class DriveException : Exception
    {
        public DriveProblem Problem { get; }

        public DriveException(DriveProblem problem, string details = "", Exception cause = null)
            : base($"{problem}: {details}", cause) => Problem = problem;
    }
}
