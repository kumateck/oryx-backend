using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.Employees;

public class UpdateEmployeeBankDetailsRequest
{
    [StringLength(20)] public string BankAccountNumber { get; set; }
}

public class UpdateEmployeeIdentityNumbersRequest
{
    [StringLength(13, ErrorMessage = "The SSNIT number cannot be longer than 13 characters.")] public string SsnitNumber { get; set; }
    [StringLength(15, ErrorMessage = "The Ghana Card number cannot be longer than 15 characters.")] public string GhanaCardNumber { get; set; }
}
