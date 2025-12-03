using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using System;

namespace ArchiveOne.Presentation;

/// <summary>
/// Converts boolean to Visibility.
/// Supports "Inverse" parameter to invert the logic.
/// Also supports string values: non-empty strings are treated as true.
/// </summary>
public class BooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        bool boolValue;
        
        // Handle boolean values
        if (value is bool b)
        {
            boolValue = b;
        }
        // Handle string values (non-empty = true, empty = false)
        else if (value is string str)
        {
            boolValue = !string.IsNullOrEmpty(str);
        }
        // Handle other objects (null check)
        else
        {
            boolValue = value != null;
        }
        
        // Check if we should invert the logic
        bool shouldInvert = parameter is string paramStr && 
                           paramStr.Equals("Inverse", StringComparison.OrdinalIgnoreCase);
        
        if (shouldInvert)
        {
            return boolValue ? Visibility.Collapsed : Visibility.Visible;
        }
        
        return boolValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (value is Visibility visibility)
        {
            // Check if we should invert the logic
            bool shouldInvert = parameter is string paramStr && 
                               paramStr.Equals("Inverse", StringComparison.OrdinalIgnoreCase);
            
            bool isVisible = visibility == Visibility.Visible;
            
            return shouldInvert ? !isVisible : isVisible;
        }
        return false;
    }
}

/// <summary>
/// Converts encoder name to Visibility for showing encoder-specific settings.
/// </summary>
public class EncoderNameToVisibilityConverter : IValueConverter
{
    public string TargetEncoder { get; set; } = string.Empty;

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is string encoderName)
        {
            return encoderName == TargetEncoder ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts enum to int for ComboBox binding.
/// </summary>
public class EnumToIntConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is Enum enumValue)
        {
            return System.Convert.ToInt32(enumValue);
        }
        return 0;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (value is int intValue && targetType.IsEnum)
        {
            return Enum.ToObject(targetType, intValue);
        }
        // Nullà¿ëS: EnumÇÃç≈èâÇÃílÇéÊìæÅAnullÇÃèÍçáÇÕ0Çï‘Ç∑
        return Enum.GetValues(targetType).GetValue(0) ?? 0;
    }
}
