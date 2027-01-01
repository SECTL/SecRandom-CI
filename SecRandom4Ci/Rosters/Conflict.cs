using System.Globalization;
using System.Text;
using ExcelDataReader;
using Microsoft.VisualBasic.FileIO;
using MiniExcelLibs;

namespace SecRandom4Ci.Rosters;


internal enum Conflict { Reject, Skip, Clear, Update }
