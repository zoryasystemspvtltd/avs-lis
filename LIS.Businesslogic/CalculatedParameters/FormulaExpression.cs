using System;
using System.Collections.Generic;
using System.Globalization;

namespace LIS.BusinessLogic.CalculatedParameters
{
    public sealed class FormulaParseException : Exception
    {
        public FormulaParseException(string message) : base(message)
        {
        }
    }

    public sealed class FormulaEvaluationException : Exception
    {
        public FormulaEvaluationException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Parses a constrained arithmetic expression. Parameter references use {ParameterCode}.
    /// No scripting, reflection, or dynamic compilation.
    /// </summary>
    public static class FormulaExpression
    {
        public static IList<string> GetReferences(string expression)
        {
            var tree = Parse(expression);
            var codes = new List<string>();
            Collect(tree, codes);
            return codes;
        }

        public static decimal Evaluate(string expression, IDictionary<string, decimal> values)
        {
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            return EvaluateNode(Parse(expression), values);
        }

        public static FormulaNode Parse(string expression)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                throw new FormulaParseException("Formula expression is required.");
            }

            var parser = new Parser(expression);
            var node = parser.ParseExpression();
            parser.ExpectEnd();
            return node;
        }

        private static void Collect(FormulaNode node, IList<string> codes)
        {
            var reference = node as ReferenceNode;
            if (reference != null)
            {
                if (!ContainsCode(codes, reference.Code))
                {
                    codes.Add(reference.Code);
                }

                return;
            }

            var unary = node as UnaryNode;
            if (unary != null)
            {
                Collect(unary.Inner, codes);
                return;
            }

            var binary = node as BinaryNode;
            if (binary != null)
            {
                Collect(binary.Left, codes);
                Collect(binary.Right, codes);
            }
        }

        private static bool ContainsCode(IList<string> codes, string code)
        {
            foreach (var existing in codes)
            {
                if (string.Equals(existing, code, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static decimal EvaluateNode(FormulaNode node, IDictionary<string, decimal> values)
        {
            var number = node as NumberNode;
            if (number != null)
            {
                return number.Value;
            }

            var reference = node as ReferenceNode;
            if (reference != null)
            {
                foreach (var pair in values)
                {
                    if (string.Equals(pair.Key, reference.Code, StringComparison.OrdinalIgnoreCase))
                    {
                        return pair.Value;
                    }
                }

                throw new FormulaEvaluationException("Parameter '" + reference.Code + "' has no numeric value.");
            }

            var unary = node as UnaryNode;
            if (unary != null)
            {
                return -EvaluateNode(unary.Inner, values);
            }

            var binary = node as BinaryNode;
            if (binary == null)
            {
                throw new FormulaEvaluationException("Formula could not be evaluated.");
            }

            var left = EvaluateNode(binary.Left, values);
            var right = EvaluateNode(binary.Right, values);
            try
            {
                switch (binary.Operator)
                {
                    case '+':
                        return left + right;
                    case '-':
                        return left - right;
                    case '*':
                        return left * right;
                    case '/':
                        if (right == 0)
                        {
                            throw new FormulaEvaluationException("Division by zero.");
                        }

                        return left / right;
                    default:
                        throw new FormulaEvaluationException("Unsupported operator.");
                }
            }
            catch (OverflowException)
            {
                throw new FormulaEvaluationException("Calculation overflow.");
            }
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _index;

            public Parser(string text)
            {
                _text = text;
            }

            public FormulaNode ParseExpression()
            {
                var node = ParseTerm();
                while (true)
                {
                    Skip();
                    if (Match('+'))
                    {
                        node = new BinaryNode('+', node, ParseTerm());
                    }
                    else if (Match('-'))
                    {
                        node = new BinaryNode('-', node, ParseTerm());
                    }
                    else
                    {
                        return node;
                    }
                }
            }

            public void ExpectEnd()
            {
                Skip();
                if (_index < _text.Length)
                {
                    throw new FormulaParseException("Formula contains unsupported text near position " + (_index + 1) + ".");
                }
            }

            private FormulaNode ParseTerm()
            {
                var node = ParseUnary();
                while (true)
                {
                    Skip();
                    if (Match('*'))
                    {
                        node = new BinaryNode('*', node, ParseUnary());
                    }
                    else if (Match('/'))
                    {
                        node = new BinaryNode('/', node, ParseUnary());
                    }
                    else
                    {
                        return node;
                    }
                }
            }

            private FormulaNode ParseUnary()
            {
                Skip();
                if (Match('-'))
                {
                    return new UnaryNode(ParseUnary());
                }

                if (Match('+'))
                {
                    return ParseUnary();
                }

                return ParsePrimary();
            }

            private FormulaNode ParsePrimary()
            {
                Skip();
                if (Match('('))
                {
                    var inner = ParseExpression();
                    Skip();
                    if (!Match(')'))
                    {
                        throw new FormulaParseException("Formula is missing a closing parenthesis.");
                    }

                    return inner;
                }

                if (Peek() == '{')
                {
                    return ParseReference();
                }

                return ParseNumber();
            }

            private FormulaNode ParseReference()
            {
                Match('{');
                var start = _index;
                while (_index < _text.Length && _text[_index] != '}')
                {
                    _index++;
                }

                if (_index >= _text.Length)
                {
                    throw new FormulaParseException("Formula is missing a closing '}' for a parameter reference.");
                }

                var code = _text.Substring(start, _index - start).Trim();
                _index++;
                if (code.Length == 0)
                {
                    throw new FormulaParseException("Formula contains an empty parameter reference.");
                }

                return new ReferenceNode(code);
            }

            private FormulaNode ParseNumber()
            {
                Skip();
                var start = _index;
                var sawDigit = false;
                if (_index < _text.Length && _text[_index] == '.')
                {
                    _index++;
                }

                while (_index < _text.Length && char.IsDigit(_text[_index]))
                {
                    sawDigit = true;
                    _index++;
                }

                if (start < _text.Length && _text[start] != '.' && _index < _text.Length && _text[_index] == '.')
                {
                    _index++;
                    while (_index < _text.Length && char.IsDigit(_text[_index]))
                    {
                        sawDigit = true;
                        _index++;
                    }
                }

                if (!sawDigit)
                {
                    throw new FormulaParseException("Formula contains an invalid number.");
                }

                var token = _text.Substring(start, _index - start);
                decimal value;
                if (!decimal.TryParse(token, NumberStyles.Number, CultureInfo.InvariantCulture, out value))
                {
                    throw new FormulaParseException("Formula contains an invalid number '" + token + "'.");
                }

                return new NumberNode(value);
            }

            private void Skip()
            {
                while (_index < _text.Length && char.IsWhiteSpace(_text[_index]))
                {
                    _index++;
                }
            }

            private char Peek()
            {
                Skip();
                return _index < _text.Length ? _text[_index] : '\0';
            }

            private bool Match(char expected)
            {
                Skip();
                if (_index < _text.Length && _text[_index] == expected)
                {
                    _index++;
                    return true;
                }

                return false;
            }
        }
    }

    public abstract class FormulaNode
    {
    }

    public sealed class NumberNode : FormulaNode
    {
        public NumberNode(decimal value)
        {
            Value = value;
        }

        public decimal Value { get; private set; }
    }

    public sealed class ReferenceNode : FormulaNode
    {
        public ReferenceNode(string code)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }

    public sealed class UnaryNode : FormulaNode
    {
        public UnaryNode(FormulaNode inner)
        {
            Inner = inner;
        }

        public FormulaNode Inner { get; private set; }
    }

    public sealed class BinaryNode : FormulaNode
    {
        public BinaryNode(char op, FormulaNode left, FormulaNode right)
        {
            Operator = op;
            Left = left;
            Right = right;
        }

        public char Operator { get; private set; }
        public FormulaNode Left { get; private set; }
        public FormulaNode Right { get; private set; }
    }
}
