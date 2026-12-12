using LIS.DtoModel;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LIS.DtoModel.Models
{
    [Table("TestResultDetails")]
    public class TestResultDetails 
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }
        public string LISParamCode { get; set; }
        public string HISParamCode { get; set; }
        public string ParamValue { get; set; }
        public string ParamUnit { get; set; }
        /// <summary>Server-calculated expected value. Does not replace <see cref="ParamValue"/>.</summary>
        public string CalculatedValue { get; set; }
        /// <summary>Expression used for the calculation that produced <see cref="CalculatedValue"/>.</summary>
        public string FormulaSnapshot { get; set; }
        /// <summary>Success, Failed, or null when calculation does not apply.</summary>
        public string CalculationStatus { get; set; }
        public string CalculationMessage { get; set; }
        public DateTime? CalculatedOn { get; set; }
        /// <summary>Analyzer, Manual, or LmsCalculated. Null means unknown legacy data and must not be guessed.</summary>
        public string ResultOrigin { get; set; }
        /// <summary>True when an analyzer actual value differs from the calculated value at the configured scale.</summary>
        public bool? HasCalculationDiscrepancy { get; set; }
        public string CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }

        /* DTO Relations */
        [ForeignKey("TestResult")]
        public long TestResultId { get; set; }
        [JsonIgnore]
        public virtual TestResult TestResult { get; set; }

        
    }
}

