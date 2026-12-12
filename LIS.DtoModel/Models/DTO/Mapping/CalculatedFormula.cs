using Newtonsoft.Json;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LIS.DtoModel.Models
{
    [Table("CalculatedFormula")]
    public class CalculatedFormula
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [JsonProperty("id")]
        public int Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("outputParameterId")]
        public int OutputParameterId { get; set; }

        /// <summary>Active or Retired. Retired formulas stay readable and cannot be newly selected.</summary>
        [JsonProperty("status")]
        public string Status { get; set; }

        public string CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string UpdatedBy { get; set; }
        public DateTime? UpdatedOn { get; set; }
    }

    [Table("CalculatedFormulaVersion")]
    public class CalculatedFormulaVersion
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [JsonProperty("id")]
        public int Id { get; set; }

        [JsonProperty("formulaId")]
        public int FormulaId { get; set; }

        [JsonProperty("versionNumber")]
        public int VersionNumber { get; set; }

        [JsonProperty("formulaExpression")]
        public string FormulaExpression { get; set; }

        [JsonProperty("readableExpression")]
        public string ReadableExpression { get; set; }

        [JsonProperty("termSnapshot")]
        public string TermSnapshot { get; set; }

        [JsonProperty("displayDecimalPlaces")]
        public int DisplayDecimalPlaces { get; set; }

        [JsonProperty("roundingMode")]
        public string RoundingMode { get; set; }

        /// <summary>Active or Retired. A retired version remains readable on mappings that already use it.</summary>
        [JsonProperty("status")]
        public string Status { get; set; }

        public string CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
    }

    [Table("CalculatedFormulaInput")]
    public class CalculatedFormulaInput
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [JsonProperty("id")]
        public int Id { get; set; }

        [JsonProperty("versionId")]
        public int VersionId { get; set; }

        [JsonProperty("parameterId")]
        public int ParameterId { get; set; }

        [JsonProperty("sortOrder")]
        public int SortOrder { get; set; }

        public string CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
    }
}
