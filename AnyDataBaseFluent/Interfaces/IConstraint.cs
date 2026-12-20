using System.IO;
using AnyDataBaseFluent.EnumTypes;

namespace AnyDataBaseFluent.Interfaces
{
    /// <summary>
	/// Template for a constraint.
	/// </summary>
    public interface IConstraint
    {
		/// <summary>
		/// Sets the name of the constraint.
		/// </summary>
		/// <param name="name">The name of the constraint.</param>
		IConstraint WithName(string name);

		/// <summary>
		/// Sets the name of the schema.
		/// </summary>
		/// <param name="schema">The schema.</param>
		IConstraint UsingSchema(string schema);

		/// <summary>
		/// Set the type of the constraint.
		/// </summary>
		/// <param name="type"></param>
		IConstraint OfType(ConstraintType type);

		/// <summary>
		/// Set the foreign key reference information of the constraint.
		/// Used with <see cref="ConstraintType.ForeignKey"/>.
		/// </summary>
		/// <param name="tableName">The name of the table the foreign key constraint is referencing.</param>
		/// <param name="columnName">The name of the column in the table the foreign key constraint is referencing.</param>
		IConstraint HasReferenceTo(string tableName, string columnName);

		/// <summary>
		/// Compares the owning numeric column to a signed 64-bit integer.
		/// Only one comparison is accepted, for example <c>Quantity &gt; 0</c>.
		/// </summary>
		/// <param name="expression">A comparison for <see cref="ConstraintType.Check"/>.</param>
		IConstraint WithExpression(string expression);

		/// <summary>
		/// Writes the constraint to writer.
		/// </summary>
		/// <param name="writer">The writer.</param>
		void Write(StreamWriter writer);
	}
}
