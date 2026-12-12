using Newtonsoft.Json;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LIS.DtoModel.Models
{
    [Table("TestParameterMappingMaster")]
    public class TestParameterMappingMaster
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [JsonProperty("id")]
        public int Id { get; set; }

        [ForeignKey("HisTest")]
        [JsonProperty("hisTestId")]
        public int HisTestId { get; set; }

        [JsonIgnore]
        public virtual HisTestMaster HisTest { get; set; }

        [ForeignKey("HisParameter")]
        [JsonProperty("hisParameterId")]
        public int HisParameterId { get; set; }

        [JsonIgnore]
        public virtual HISParameterMaster HisParameter { get; set; }

        [JsonProperty("isActive")]
        public bool IsActive { get; set; }

        [Range(1, int.MaxValue)]
        [JsonProperty("sequence")]
        public int Sequence { get; set; }

        /// <summary>When true, this test parameter is calculated by the server. Existing rows stay false.</summary>
        [JsonProperty("isCalculated")]
        public bool IsCalculated { get; set; }

        /// <summary>Pathologist-supplied expression. Null unless <see cref="IsCalculated"/> is true.</summary>
        [JsonProperty("formulaExpression")]
        public string FormulaExpression { get; set; }

        /// <summary>Laboratory-configured display scale. Null unless calculated. No clinical default is applied in code.</summary>
        [JsonProperty("displayDecimalPlaces")]
        public int? DisplayDecimalPlaces { get; set; }

        /// <summary>One of the supported decimal rounding mode names. Null unless calculated.</summary>
        [JsonProperty("roundingMode")]
        public string RoundingMode { get; set; }

        /// <summary>Library version copied onto this mapping. Null for a measured mapping or a calculated mapping saved before the library.</summary>
        [JsonProperty("formulaVersionId")]
        public int? FormulaVersionId { get; set; }

        [NotMapped]
        [JsonProperty("formulaReadableExpression")]
        public string FormulaReadableExpression { get; set; }

        [NotMapped]
        [JsonProperty("formulaName")]
        public string FormulaName { get; set; }

        [NotMapped]
        [JsonProperty("formulaVersionNumber")]
        public int? FormulaVersionNumber { get; set; }

        [NotMapped]
        [JsonProperty("formulaStatus")]
        public string FormulaStatus { get; set; }

        public string CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }

        [NotMapped]
        [JsonProperty("hisTestCode")]
        public string HISTestCode { get; set; }

        [NotMapped]
        [JsonProperty("hisTestCodeDescription")]
        public string HISTestCodeDescription { get; set; }

        [NotMapped]
        [JsonProperty("hisParamCode")]
        public string HISParamCode { get; set; }

        [NotMapped]
        [JsonProperty("hisParamDescription")]
        public string HISParamDescription { get; set; }
    }
}
