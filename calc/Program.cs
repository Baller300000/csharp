using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;

public class Program
{
	public static void Main()
	{
		//List of strings
		List<string> operandList = new List<string>()
		{
			"add",
			"+",
			"subtract",
			"-",
			"multiply",
			"*",
			"divide",
			"/",
			"sqrt",
			"pythag",
			"sin",
			"info",
			"?",
			"rng",
		};

		//Getting the operation (or full expression)
		Console.WriteLine("Supported operations: add (+), subtract (-), multiply (*), divide (/), sqrt, pythag, sin, rng and info (?)");
		Console.WriteLine("Enter operation or full expression (e.g. 1+1 or 1 add 1): ");
		string? rawInput = Console.ReadLine();
		if (string.IsNullOrWhiteSpace(rawInput))
		{
			Console.WriteLine("No input provided");
			return;
		}

		string input = rawInput.Trim().ToLower();

		// Local helpers: tokenizer, shunting-yard to RPN, and RPN evaluator
		List<string> Tokenize(string s)
		{
			var toks = new List<string>();
			int i = 0;
			while (i < s.Length)
			{
				char c = s[i];
				if (char.IsWhiteSpace(c)) { i++; continue; }
				if (char.IsDigit(c) || c == '.' || (c == '-' && i + 1 < s.Length && (char.IsDigit(s[i + 1]) || s[i + 1] == '.')))
				{
					int start = i;
					i++;
					while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
					toks.Add(s.Substring(start, i - start));
					continue;
				}
				if (char.IsLetter(c))
				{
					int start = i;
					while (i < s.Length && char.IsLetter(s[i])) i++;
					var id = s.Substring(start, i - start);
					switch (id)
					{
						case "add": toks.Add("+"); break;
						case "subtract": toks.Add("-"); break;
						case "multiply": toks.Add("*"); break;
						case "divide": toks.Add("/"); break;
						default: toks.Add(id); break; // functions like sqrt, sin, pythag, rng
					}
					continue;
				}
				if ("+-*/(),".Contains(c))
				{
					toks.Add(c.ToString());
					i++;
					continue;
				}
				// unknown char, skip
				i++;
			}
			return toks;
		}

		List<string> ToRPN(List<string> tokens)
		{
			var outQ = new List<string>();
			var opS = new Stack<string>();
			int Prec(string op) => op == "+" || op == "-" ? 1 : (op == "*" || op == "/" ? 2 : 0);
			bool IsOperator(string t) => t == "+" || t == "-" || t == "*" || t == "/";

			for (int i = 0; i < tokens.Count; i++)
			{
				var t = tokens[i];
				if (double.TryParse(t, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _))
				{
					outQ.Add(t);
				}
				else if (t == "sqrt" || t == "sin" || t == "pythag" || t == "rng")
				{
					opS.Push(t);
				}
				else if (IsOperator(t))
				{
					while (opS.Count > 0 && IsOperator(opS.Peek()) && (Prec(opS.Peek()) > Prec(t) || (Prec(opS.Peek()) == Prec(t))))
					{
						outQ.Add(opS.Pop());
					}
					opS.Push(t);
				}
				else if (t == ",")
				{
					while (opS.Count > 0 && opS.Peek() != "(") outQ.Add(opS.Pop());
				}
				else if (t == "(")
				{
					opS.Push(t);
				}
				else if (t == ")")
				{
					while (opS.Count > 0 && opS.Peek() != "(") outQ.Add(opS.Pop());
					if (opS.Count > 0 && opS.Peek() == "(") opS.Pop();
					if (opS.Count > 0 && (opS.Peek() == "sqrt" || opS.Peek() == "sin" || opS.Peek() == "pythag" || opS.Peek() == "rng")) outQ.Add(opS.Pop());
				}
				else
				{
					// unknown token (could be function without parentheses), push
					opS.Push(t);
				}
			}
			while (opS.Count > 0) outQ.Add(opS.Pop());
			return outQ;
		}

		double? EvalRPN(List<string> rpn)
		{
			var st = new Stack<double>();
			var rnd = new Random();
			foreach (var tk in rpn)
			{
				if (double.TryParse(tk, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out double n)) { st.Push(n); continue; }
				switch (tk)
				{
					case "+": { var b = st.Pop(); var a = st.Pop(); st.Push(a + b); break; }
					case "-": { var b = st.Pop(); var a = st.Pop(); st.Push(a - b); break; }
					case "*": { var b = st.Pop(); var a = st.Pop(); st.Push(a * b); break; }
					case "/": { var b = st.Pop(); var a = st.Pop(); if (b == 0) throw new Exception("Divide by zero"); st.Push(a / b); break; }
					case "sqrt": { var a = st.Pop(); if (a < 0) throw new Exception("Sqrt of negative"); st.Push(Math.Sqrt(a)); break; }
					case "sin": { var a = st.Pop(); st.Push(Math.Sin(a * Math.PI / 180)); break; }
					case "pythag": { var b = st.Pop(); var a = st.Pop(); if (a <= 0 || b <= 0) throw new Exception("Pythag requires positive"); st.Push(Math.Sqrt(a * a + b * b)); break; }
					case "rng": { var b = st.Pop(); var a = st.Pop(); var min = Math.Min(a, b); var max = Math.Max(a, b); st.Push(rnd.NextDouble() * (max - min) + min); break; }
					default: throw new Exception("Unknown token " + tk);
				}
			}
			if (st.Count == 1) return st.Pop();
			return null;
		}

		bool TryParseAndEvalExpression(string expr, out double value)
		{
			value = 0;
			// First try the existing tokenizer + shunting-yard evaluator
			try
			{
				var toks = Tokenize(expr);
				if (toks.Count > 0)
				{
					var rpn = ToRPN(toks);
					var res = EvalRPN(rpn);
					if (res.HasValue) { value = res.Value; return true; }
				}
			}
			catch
			{
				// fall through to fallback
			}

			// Fallback: use DataTable.Compute for plain arithmetic expressions (supports + - * / and parentheses)
			try
			{
				var dt = new DataTable();
				dt.Locale = System.Globalization.CultureInfo.InvariantCulture;
				var obj = dt.Compute(expr, string.Empty);
				if (obj != null)
				{
					if (double.TryParse(obj.ToString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out double val))
					{
						value = val;
						return true;
					}
				}
			}
			catch
			{
				// ignore and return false below
			}

			return false;
		}

		// Try to detect an inline expression (e.g. "1+1", "1add1", "sqrt9")
		string? operation = null;
		double[]? numbers = null;

		if (operandList.Contains(input))
		{
			// user supplied only the operation, ask for numbers next
			operation = input;
			Console.WriteLine("Enter numbers separated by commas: ");
			string? numsLine = Console.ReadLine();
			if (string.IsNullOrWhiteSpace(numsLine))
			{
				Console.WriteLine("No numbers provided");
				return;
			}
			string[] numberStrings = numsLine.Split(',');
			try
			{
				numbers = numberStrings.Select(n => Convert.ToDouble(n.Trim())).ToArray();
			}
			catch
			{
				Console.WriteLine("Contains an invalid number");
				return;
			}
		}
		else if (input == "info")
		{
			Console.WriteLine("The supported operations in this version are: add, subtract, multiply, divide, sqrt, pythag, sin and rng.");
			return;
		}
		else
		{
			// Support chained binary ops in one instruction, e.g. "1 add 2 multiply 3"
			var spaceParts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (spaceParts.Length >= 3)
			{
				bool chainOk = true;
				var opsChain = new List<string>();
				var numsChain = new List<double>();
				double firstVal;
				if (!double.TryParse(spaceParts[0], out firstVal))
					chainOk = false;
				else
				{
					for (int i = 1; i < spaceParts.Length; i += 2)
					{
						if (i + 1 >= spaceParts.Length)
						{
							chainOk = false;
							break;
						}
						string op = spaceParts[i];
						string sval = spaceParts[i + 1];
						double v;
						if (!double.TryParse(sval, out v))
						{
							chainOk = false;
							break;
						}
						if (!new string[] { "add", "+", "subtract", "-", "multiply", "*", "divide", "/" }.Contains(op))
						{
							chainOk = false;
							break;
						}
						opsChain.Add(op);
						numsChain.Add(v);
					}
				}

				if (chainOk && opsChain.Count > 0)
				{
					double res = firstVal;
					for (int i = 0; i < opsChain.Count; i++)
					{
						switch (opsChain[i])
						{
							case "add":
							case "+":
								res += numsChain[i];
								break;
							case "subtract":
							case "-":
								res -= numsChain[i];
								break;
							case "multiply":
							case "*":
								res *= numsChain[i];
								break;
							case "divide":
							case "/":
								if (numsChain[i] == 0)
								{
									Console.WriteLine("Divide by zero not allowed!");
									return;
								}
								res /= numsChain[i];
								break;
						}
					}
					Console.WriteLine("Result: " + res);
					return;
				}
			}

			// Try the expression parser (supports precedence and parentheses)
			if (TryParseAndEvalExpression(input, out double exprResult))
			{
				Console.WriteLine("Result: " + exprResult);
				return;
			}

			// look for any known token inside the input (prefer longer tokens first)
			var tokens = operandList.OrderByDescending(s => s.Length).ToList();
			bool matched = false;
			foreach (var token in tokens)
			{
				if (!input.Contains(token))
					continue;

				operation = token;

				// Split on the token to extract numeric parts
				var parts = input.Split(new string[] { token }, StringSplitOptions.RemoveEmptyEntries)
								 .Select(p => p.Trim())
								 .Where(p => p.Length > 0)
								 .ToArray();

				var parsed = new List<double>();
				bool ok = true;
				foreach (var part in parts)
				{
					// If a part contains commas (e.g. "1,2") split further
					var sub = part.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim());
					foreach (var s in sub)
					{
						if (double.TryParse(s, out double v))
							parsed.Add(v);
						else
						{
							ok = false;
							break;
						}
					}
					if (!ok) break;
				}

				if (ok && parsed.Count > 0)
				{
					numbers = parsed.ToArray();
					matched = true;
					break;
				}
				// otherwise keep searching (handles ambiguous inputs)
			}

			if (!matched)
			{
				Console.WriteLine("Not a supported operation");
				return;
			}
		}

		//Console.WriteLine(numbers[1]); Debug to see if the numbers were recieved and converted

		if (numbers == null)
		{
			Console.WriteLine("No numbers provided");
			return;
		}

		double result = 0.0; //I think this needs a number so that the compiler knows that if it doesnt get a number it can print something. 

		//Switch cases for all the operands
		switch (operation)
		{
			//This is pretty simple
			case "add" or "+":
				result = numbers.Sum();
				break;

			case "subtract" or "-":
				result = numbers[0];
				//
				for (int i = 1; i < numbers.Length; i++)
				{
					result -= numbers[i];
				}
				break;
			case "multiply" or "*":
				result = numbers[0];
				for (int i = 1; i < numbers.Length; i++)
				{
					result *= numbers[i];
				}
				break;
			case "divide" or "/":
				result = numbers[0];
				for (int i = 1; i < numbers.Length; i++)
				{
					//Check for a zero anywhere in the divide function
					if (numbers[i] == 0)
					{
						Console.WriteLine("Divide by zero not allowed!");
						return;
					}
					result /= numbers[i];
				}
				break;
			case "sqrt":
				result = numbers[0];
				for (int i = 0; i < numbers.Length; i++)
				{
					//Check if the sqrt operation has a negative number
					if (numbers[i] < 0)
					{
						Console.WriteLine("The square root of negative numbers is not defined");
						return;
					}
				}
				//Check if the sqrt operand has more than one number. If so stop application.
				if (numbers.Length >= 2)
				{
					Console.WriteLine("Can only square root one number at a time.");
					return;
				}

				result = Math.Sqrt(numbers[0]);
				break;
			case "pythag":
				result = numbers[0];
				for (int i = 0; i < numbers.Length; i++)
				{
					if (numbers[i] <= 0)
					{
						//Check for 0 or below anywhere in the pythag function
						Console.WriteLine("Cannot include 0 or a negative number in the pythaogrean theorem");
						return;
					}
				}

				if (numbers.Length >= 3)
				{
					//Check for 3 or more numbers
					Console.WriteLine("Pythagorean theorem only takes 2 numbers.");
					return;
				}

				result = Math.Sqrt(Math.Pow(numbers[0], 2) + Math.Pow(numbers[1], 2));
				break;
			case "sin":
				if (numbers.Length >= 2)
				{
					//Check for 2 or more numbers
					Console.WriteLine("Can only Sin one number at a time.");
					return;
				}
				//Math is hard
				result = Math.Sin(numbers[0] * Math.PI / 180);
				break;
			case "rng":
				if (numbers.Length != 2)
				{
					Console.WriteLine("RNG requires exactly 2 values");
					return;
				}
				double min = Math.Min(numbers[0], numbers[1]);
				double max = Math.Max(numbers[0], numbers[1]);
				result = new Random().NextDouble() * (max - min) + min;
				break;
			default:
				//Default if the input is not a supported operand. This can't really get called as we check the operand after it gets entered.
				Console.WriteLine("Not a supported operation");
				Console.WriteLine("If you see this create a bug report on GitHub");
				return;
		}

		//Writing the result to console
		Console.WriteLine("Result: " + result);
	}
}

